using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace UltimateKtv.Playback
{
    /// <summary>評分模式：Fun (寬鬆歡唱 60-100) 或 Practice (嚴格練歌 0-100)。</summary>
    public enum PitchScoringMode
    {
        Fun = 0,
        Practice = 1
    }

    /// <summary>單一參考或即時音高取樣點。</summary>
    public sealed record PitchSample(double TimestampMs, double F0Hz, double Confidence);

    /// <summary>單一樂句的評分明細。</summary>
    public sealed record PhraseScore(
        int PhraseIndex,
        double StartMs,
        double EndMs,
        double Score,
        double PitchAccuracyPercent,
        double TimingAccuracyPercent,
        int ScoredFrames);

    /// <summary>即時評分快照，供 UI / 疊加層顯示。</summary>
    public sealed record LiveScoreSnapshot(
        double CurrentScore,
        double PhraseScore,
        double PitchAccuracyPercent,
        double TimingAccuracyPercent,
        double CentsError,
        bool IsOnPitch,
        PitchScoringMode Mode,
        int CurrentCombo = 0,
        int MaxCombo = 0,
        string RatingTag = "");

    /// <summary>
    /// 雙模式 KTV 音準評分引擎：
    /// - Fun Mode（寬鬆歡唱）：60-100 分數曲線，寬容客廳喇叭回授與八度演唱。
    /// - Practice Mode（嚴格練歌）：0-100 分數曲線，嚴格半音準度 + 節奏時機 + 逐句明細。
    /// - 支援自動升降 Key 移調補償與可調式喇叭到麥克風延遲補償 (ms)。
    /// </summary>
    public sealed class PitchScorer
    {
        private sealed class PitchFileDto
        {
            [JsonProperty("frames")]
            public List<PitchFileFrameDto>? Frames { get; set; }
        }

        private sealed class PitchFileFrameDto
        {
            [JsonProperty("t")]
            public double T { get; set; }

            [JsonProperty("f")]
            public double F { get; set; }

            [JsonProperty("c")]
            public double C { get; set; }
        }

        private sealed class PhraseAccumulator
        {
            public int Index { get; init; }
            public double StartMs { get; init; }
            public double EndMs { get; set; }
            public int ExpectedVoicedFrames { get; set; }
            public int MatchedTimingFrames { get; set; }
            public double FunPitchSum { get; set; }
            public double PracticePitchSum { get; set; }
            public int ScoredFrames { get; set; }
        }

        private readonly List<PitchSample> _reference = new();
        private readonly List<PhraseAccumulator> _phrases = new();

        private int _totalExpectedVoiced;
        private int _totalMatchedTiming;
        private int _currentCombo;
        private int _maxCombo;
        private string _lastRatingTag = "";
        private int _totalScoredFrames;
        private double _totalFunPitchSum;
        private double _totalPracticePitchSum;
        private int _activePhraseIdx = -1;

        /// <summary>目前評分模式，可隨時切換。</summary>
        public PitchScoringMode Mode { get; set; } = PitchScoringMode.Fun;

        /// <summary>升降 Key 偏移（半音數，例如 +2 升兩個半音，-1 降一個半音）。</summary>
        public int KeyShiftSemitones { get; set; } = 0;

        /// <summary>喇叭到麥克風的延遲補償（毫秒）。</summary>
        public double LatencyCompensationMs { get; set; } = 80.0;

        /// <summary>是否允許八度等效（男女生唱高/低八度仍算準）。</summary>
        public bool AllowOctaveEquivalence { get; set; } = true;

        /// <summary>參考音高軌跡（唯讀）。</summary>
        public IReadOnlyList<PitchSample> ReferenceTrack => _reference;

        /// <summary>目前已計分的有效音高影格數。</summary>
        public int TotalScoredFrames => _totalScoredFrames;

        /// <summary>從 .pitch JSON 檔案載入參考音高。</summary>
        public bool LoadReferenceFromFile(string pitchFilePath)
        {
            if (string.IsNullOrWhiteSpace(pitchFilePath) || !File.Exists(pitchFilePath))
                return false;

            try
            {
                string json = File.ReadAllText(pitchFilePath);
                var dto = JsonConvert.DeserializeObject<PitchFileDto>(json);
                if (dto?.Frames == null || dto.Frames.Count == 0)
                    return false;

                var samples = dto.Frames.Select(f => new PitchSample(f.T, f.F, f.C));
                LoadReference(samples);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>直接載入參考音高序列並自動切分樂句。</summary>
        public void LoadReference(IEnumerable<PitchSample> samples)
        {
            _reference.Clear();
            _reference.AddRange(samples.OrderBy(s => s.TimestampMs));
            ResetScore();
            BuildPhrases();
        }

        /// <summary>重置目前累積分數（保留已載入的參考音高）。</summary>
        public void ResetScore()
        {
            _totalExpectedVoiced = 0;
            _totalMatchedTiming = 0;
            _currentCombo = 0;
            _maxCombo = 0;
            _lastRatingTag = "";
            _totalScoredFrames = 0;
            _totalFunPitchSum = 0.0;
            _totalPracticePitchSum = 0.0;
            _activePhraseIdx = -1;

            foreach (var p in _phrases)
            {
                p.ExpectedVoicedFrames = 0;
                p.MatchedTimingFrames = 0;
                p.FunPitchSum = 0.0;
                p.PracticePitchSum = 0.0;
                p.ScoredFrames = 0;
            }
        }

        /// <summary>
        /// 評估一幀即時歌聲，回傳最新評分快照。
        /// </summary>
        public LiveScoreSnapshot EvaluateFrame(double playbackTimeMs, double singerF0Hz, double singerConfidence)
        {
            double compensatedTimeMs = Math.Max(0.0, playbackTimeMs - LatencyCompensationMs);
            var refSample = FindNearestReference(compensatedTimeMs, maxGapMs: 60.0);

            if (refSample == null || refSample.F0Hz <= 0.0 || refSample.Confidence < 0.35)
            {
                return BuildSnapshot(centsError: 0.0, isOnPitch: false);
            }

            // Apply key-shift transposition to reference F0
            double transposedRefHz = TransposeHz(refSample.F0Hz, KeyShiftSemitones);

            int phraseIdx = FindPhraseIndex(compensatedTimeMs);
            if (phraseIdx >= 0) _activePhraseIdx = phraseIdx;

            _totalExpectedVoiced++;
            if (phraseIdx >= 0) _phrases[phraseIdx].ExpectedVoicedFrames++;

            // Minimum confidence threshold (more forgiving in Fun mode to handle living-room acoustics)
            double minSingerConf = Mode == PitchScoringMode.Fun ? 0.30 : 0.45;
            bool singerVoiced = singerF0Hz > 0.0 && singerConfidence >= minSingerConf;

            if (!singerVoiced)
            {
                // Unvoiced during a voiced reference frame -> hurts timing in Practice mode,
                // gently ignored in Fun mode unless prolonged
                return BuildSnapshot(centsError: 0.0, isOnPitch: false);
            }

            _totalMatchedTiming++;
            if (phraseIdx >= 0) _phrases[phraseIdx].MatchedTimingFrames++;

            double semitoneError = ComputeSignedSemitoneError(singerF0Hz, transposedRefHz, AllowOctaveEquivalence);
            double absSemitones = Math.Abs(semitoneError);
            double centsError = semitoneError * 100.0;

            // Compute frame quality for BOTH modes simultaneously so switching Mode mid-song is seamless!
            double funQuality = ComputeFunFrameQuality(absSemitones);
            double practiceQuality = ComputePracticeFrameQuality(absSemitones);

            _totalScoredFrames++;
            _totalFunPitchSum += funQuality;
            _totalPracticePitchSum += practiceQuality;

            if (phraseIdx >= 0)
            {
                var p = _phrases[phraseIdx];
                p.ScoredFrames++;
                p.FunPitchSum += funQuality;
                p.PracticePitchSum += practiceQuality;
            }

            bool isOnPitch = Mode == PitchScoringMode.Fun ? absSemitones <= 1.5 : absSemitones <= 0.5;
            double absCents = Math.Abs(centsError);
            if (isOnPitch)
            {
                _currentCombo++;
                if (_currentCombo > _maxCombo) _maxCombo = _currentCombo;
                _lastRatingTag = absCents <= 45.0 ? "PERFECT!" : (absCents <= 90.0 ? "GREAT!" : "GOOD");
            }
            else if (singerF0Hz > 0.0)
            {
                _currentCombo = 0;
                _lastRatingTag = "";
            }

            return BuildSnapshot(centsError, isOnPitch);
        }

        /// <summary>取得目前總分（依當前 Mode 計算）。</summary>
        public double GetCurrentScore()
        {
            return ComputeModeScore(
                _totalFunPitchSum,
                _totalPracticePitchSum,
                _totalScoredFrames,
                _totalMatchedTiming,
                _totalExpectedVoiced,
                Mode);
        }

        /// <summary>取得逐句評分明細（Practice Mode 練歌報告用）。</summary>
        public IReadOnlyList<PhraseScore> GetPhraseBreakdown()
        {
            var list = new List<PhraseScore>(_phrases.Count);
            foreach (var p in _phrases)
            {
                double pitchAcc = p.ScoredFrames > 0
                    ? (Mode == PitchScoringMode.Fun ? p.FunPitchSum / p.ScoredFrames : p.PracticePitchSum / p.ScoredFrames) * 100.0
                    : 0.0;
                double timingAcc = p.ExpectedVoicedFrames > 0
                    ? (double)p.MatchedTimingFrames / p.ExpectedVoicedFrames * 100.0
                    : 0.0;
                double score = ComputeModeScore(
                    p.FunPitchSum,
                    p.PracticePitchSum,
                    p.ScoredFrames,
                    p.MatchedTimingFrames,
                    p.ExpectedVoicedFrames,
                    Mode);

                list.Add(new PhraseScore(
                    p.Index,
                    p.StartMs,
                    p.EndMs,
                    Math.Round(score, 1),
                    Math.Round(pitchAcc, 1),
                    Math.Round(timingAcc, 1),
                    p.ScoredFrames));
            }
            return list;
        }

        public static double TransposeHz(double f0Hz, int semitones)
            => semitones == 0 ? f0Hz : f0Hz * Math.Pow(2.0, semitones / 12.0);

        /// <summary>
        /// 計算演唱音高與參考音高的半音誤差；若啟用八度等效，會折疊到 [-6, +6] 半音區間。
        /// </summary>
        public static double ComputeSignedSemitoneError(double singerHz, double refHz, bool allowOctaveEquivalence)
        {
            double diff = YinPitchDetector.SemitoneDiff(singerHz, refHz);
            if (!allowOctaveEquivalence) return diff;

            // Fold to nearest octave: [-6, +6] semitones
            double folded = diff - 12.0 * Math.Round(diff / 12.0);
            return folded;
        }

        private static double ComputeFunFrameQuality(double absSemitones)
        {
            // Fun mode: <= 1.5 semitones = 1.0, linear decay to 0.0 at 4.0 semitones
            if (absSemitones <= 1.5) return 1.0;
            if (absSemitones >= 4.0) return 0.0;
            return 1.0 - (absSemitones - 1.5) / 2.5;
        }

        private static double ComputePracticeFrameQuality(double absSemitones)
        {
            // Practice mode: <= 0.35 semitones (35 cents) = 1.0, linear decay to 0.0 at 2.0 semitones
            if (absSemitones <= 0.35) return 1.0;
            if (absSemitones >= 2.0) return 0.0;
            return 1.0 - (absSemitones - 0.35) / 1.65;
        }

        private static double ComputeModeScore(
            double funPitchSum,
            double practicePitchSum,
            int scoredFrames,
            int matchedTiming,
            int expectedVoiced,
            PitchScoringMode mode)
        {
            if (mode == PitchScoringMode.Fun)
            {
                if (scoredFrames == 0) return 60.0;
                double avgQuality = Math.Clamp(funPitchSum / scoredFrames, 0.0, 1.0);
                // Smooth generous curve: 60 to 100
                return Math.Clamp(60.0 + 40.0 * Math.Pow(avgQuality, 0.75), 60.0, 100.0);
            }
            else
            {
                if (expectedVoiced == 0) return 0.0;
                double pitchAcc = scoredFrames > 0 ? Math.Clamp(practicePitchSum / scoredFrames, 0.0, 1.0) : 0.0;
                double timingAcc = Math.Clamp((double)matchedTiming / expectedVoiced, 0.0, 1.0);
                // Practice mode: 75% pitch accuracy + 25% timing accuracy -> 0 to 100
                return Math.Clamp((0.75 * pitchAcc + 0.25 * timingAcc) * 100.0, 0.0, 100.0);
            }
        }

        private LiveScoreSnapshot BuildSnapshot(double centsError, bool isOnPitch)
        {
            double currentScore = GetCurrentScore();
            double pitchAcc = _totalScoredFrames > 0
                ? (Mode == PitchScoringMode.Fun ? _totalFunPitchSum / _totalScoredFrames : _totalPracticePitchSum / _totalScoredFrames) * 100.0
                : 0.0;
            double timingAcc = _totalExpectedVoiced > 0
                ? (double)_totalMatchedTiming / _totalExpectedVoiced * 100.0
                : 0.0;

            double phraseScore = currentScore;
            if (_activePhraseIdx >= 0 && _activePhraseIdx < _phrases.Count)
            {
                var p = _phrases[_activePhraseIdx];
                phraseScore = ComputeModeScore(
                    p.FunPitchSum, p.PracticePitchSum, p.ScoredFrames,
                    p.MatchedTimingFrames, p.ExpectedVoicedFrames, Mode);
            }

            return new LiveScoreSnapshot(
                Math.Round(currentScore, 1),
                Math.Round(phraseScore, 1),
                Math.Round(pitchAcc, 1),
                Math.Round(timingAcc, 1),
                Math.Round(centsError, 1),
                isOnPitch,
                Mode,
                _currentCombo,
                _maxCombo,
                _lastRatingTag);
        }

        private PitchSample? FindNearestReference(double timeMs, double maxGapMs)
        {
            if (_reference.Count == 0) return null;

            int lo = 0, hi = _reference.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (_reference[mid].TimestampMs < timeMs) lo = mid + 1;
                else hi = mid - 1;
            }

            PitchSample? best = null;
            double bestDist = maxGapMs;

            if (lo < _reference.Count)
            {
                double d = Math.Abs(_reference[lo].TimestampMs - timeMs);
                if (d <= bestDist) { bestDist = d; best = _reference[lo]; }
            }
            if (lo - 1 >= 0)
            {
                double d = Math.Abs(_reference[lo - 1].TimestampMs - timeMs);
                if (d <= bestDist) { best = _reference[lo - 1]; }
            }

            return best;
        }

        private void BuildPhrases()
        {
            _phrases.Clear();
            const double phraseGapMs = 600.0;
            PhraseAccumulator? current = null;

            foreach (var s in _reference)
            {
                if (s.F0Hz <= 0.0) continue;

                if (current == null || s.TimestampMs - current.EndMs > phraseGapMs)
                {
                    current = new PhraseAccumulator
                    {
                        Index = _phrases.Count,
                        StartMs = s.TimestampMs,
                        EndMs = s.TimestampMs
                    };
                    _phrases.Add(current);
                }
                else
                {
                    current.EndMs = s.TimestampMs;
                }
            }
        }

        private int FindPhraseIndex(double timeMs)
        {
            for (int i = 0; i < _phrases.Count; i++)
            {
                if (timeMs >= _phrases[i].StartMs - 100.0 && timeMs <= _phrases[i].EndMs + 100.0)
                    return i;
            }
            return -1;
        }
    }
}

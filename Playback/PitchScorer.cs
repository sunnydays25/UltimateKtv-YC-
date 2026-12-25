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
        string RatingTag = "",
        int RatingEventId = 0,
        double FinalScore = 0.0,
        double CoveragePercent = 0.0,
        bool HasStartedSinging = false,
        double ScoreDelta = 0.0);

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
        private int _referenceVoicedCount;
        private int _currentCombo;
        private int _maxCombo;
        private string _lastRatingTag = "";
        private int _totalScoredFrames;
        private double _totalFunPitchSum;
        private double _totalPracticePitchSum;
        private int _activePhraseIdx = -1;

        private double _liveFunEma = 0.36;
        private double _livePracticeEma = 0.36;
        private double _previousLiveScore = 71.2;
        private int _consecutiveMissedVoiced;
        private int _consecutiveOnPitchFrames;
        private int _ratingEventId;
        private double _lastRatingBurstTimeMs = -1.0;
        private double _prevVoicedSingerHz;
        private double _prevVoicedRefHz;
        private double _prevVoicedTimeMs = -1.0;

        public PitchScorer()
        {
            ResetScore();
        }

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
            _referenceVoicedCount = _reference.Count(s => s.F0Hz > 0.0 && s.Confidence >= 0.35);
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

            _liveFunEma = 0.36;
            _livePracticeEma = 0.36;
            _previousLiveScore = GetLiveScore();
            _consecutiveMissedVoiced = 0;
            _consecutiveOnPitchFrames = 0;
            _ratingEventId = 0;
            _lastRatingBurstTimeMs = -1.0;
            _prevVoicedSingerHz = 0.0;
            _prevVoicedRefHz = 0.0;
            _prevVoicedTimeMs = -1.0;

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
                // Instrumental intro/break: hold live EMAs steady, clear burst state
                _consecutiveOnPitchFrames = 0;
                _lastRatingTag = "";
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
                // Unvoiced during a voiced reference frame -> clear rating immediately; decay after 4 consecutive misses
                _consecutiveMissedVoiced++;
                _consecutiveOnPitchFrames = 0;
                _lastRatingTag = "";
                if (_consecutiveMissedVoiced >= 4)
                {
                    _currentCombo = 0;
                    _liveFunEma += (0.10 - _liveFunEma) * 0.045;
                    _livePracticeEma += (0.0 - _livePracticeEma) * 0.045;
                }
                return BuildSnapshot(centsError: 0.0, isOnPitch: false);
            }

            _consecutiveMissedVoiced = 0;
            _totalMatchedTiming++;
            if (phraseIdx >= 0) _phrases[phraseIdx].MatchedTimingFrames++;

            double semitoneError = ComputeSignedSemitoneError(singerF0Hz, transposedRefHz, AllowOctaveEquivalence);
            double absSemitones = Math.Abs(semitoneError);
            double centsError = semitoneError * 100.0;

            // Compute frame quality for BOTH modes simultaneously so switching Mode mid-song is seamless!
            double funQuality = ComputeFunFrameQuality(absSemitones);
            double practiceQuality = ComputePracticeFrameQuality(absSemitones);

            // Speech glide penalty: sudden large pitch jump in singer while reference melody stays steady
            if (_prevVoicedSingerHz > 0.0
                && _prevVoicedRefHz > 0.0
                && playbackTimeMs - _prevVoicedTimeMs >= 0.0
                && playbackTimeMs - _prevVoicedTimeMs <= 160.0)
            {
                double singerJump = Math.Abs(YinPitchDetector.SemitoneDiff(singerF0Hz, _prevVoicedSingerHz));
                double refJump = Math.Abs(YinPitchDetector.SemitoneDiff(transposedRefHz, _prevVoicedRefHz));
                if (singerJump > 2.8 && refJump < 1.0)
                {
                    funQuality *= 0.35;
                    practiceQuality *= 0.35;
                }
            }

            _prevVoicedSingerHz = singerF0Hz;
            _prevVoicedRefHz = transposedRefHz;
            _prevVoicedTimeMs = playbackTimeMs;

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

            bool isOnPitch = Mode == PitchScoringMode.Fun ? absSemitones <= 1.25 : absSemitones <= 0.50;
            double absCents = Math.Abs(centsError);
            if (isOnPitch)
            {
                _consecutiveOnPitchFrames++;
                _currentCombo++;
                if (_currentCombo > _maxCombo) _maxCombo = _currentCombo;

                if (_consecutiveOnPitchFrames >= 3
                    && (_lastRatingBurstTimeMs < 0.0
                        || playbackTimeMs < _lastRatingBurstTimeMs
                        || playbackTimeMs - _lastRatingBurstTimeMs >= 750.0))
                {
                    _ratingEventId++;
                    _lastRatingBurstTimeMs = playbackTimeMs;
                    _lastRatingTag = absCents <= 40.0 ? "PERFECT!!" : (absCents <= 85.0 ? "GREAT!" : "GOOD");
                }
            }
            else
            {
                _consecutiveOnPitchFrames = 0;
                _currentCombo = 0;
                _lastRatingTag = "";
            }

            // Asymmetric real-time dynamic EMA updates (drops faster than it climbs)
            double comboBoost = Math.Min(0.06, _currentCombo * 0.002);
            double funTarget = Math.Clamp(funQuality + comboBoost, 0.0, 1.0);
            double alphaFun = funTarget >= _liveFunEma ? 0.055 : 0.095;
            _liveFunEma += (funTarget - _liveFunEma) * alphaFun;

            double pracTarget = Math.Clamp(practiceQuality + comboBoost * 0.5, 0.0, 1.0);
            double alphaPrac = pracTarget >= _livePracticeEma ? 0.055 : 0.095;
            _livePracticeEma += (pracTarget - _livePracticeEma) * alphaPrac;

            return BuildSnapshot(centsError, isOnPitch);
        }

        /// <summary>取得即時動態分數（依當前 Mode 計算）。</summary>
        public double GetLiveScore()
        {
            return Mode == PitchScoringMode.Fun
                ? Math.Clamp(55.0 + 45.0 * _liveFunEma, 55.0, 100.0)
                : Math.Clamp(100.0 * _livePracticeEma, 0.0, 100.0);
        }

        /// <summary>取得整首結算總分（依當前 Mode 與涵蓋率計算）。</summary>
        public double GetFinalScore()
        {
            double rawCoverage = _totalExpectedVoiced > 0
                ? Math.Clamp((double)_totalMatchedTiming / _totalExpectedVoiced, 0.0, 1.0)
                : 0.0;
            double coverageFactor = Math.Clamp(rawCoverage / 0.72, 0.0, 1.0);
            int minWarmup = Math.Min(45, Math.Max(1, (int)Math.Ceiling(_referenceVoicedCount * 0.5)));
            double warmupFactor = Math.Clamp((double)_totalMatchedTiming / minWarmup, 0.0, 1.0);
            double participation = coverageFactor * warmupFactor;

            if (Mode == PitchScoringMode.Fun)
            {
                if (_totalScoredFrames == 0) return 60.0;
                double avgQ = Math.Clamp(_totalFunPitchSum / _totalScoredFrames, 0.0, 1.0);
                double effectiveQ = avgQ * (0.20 + 0.80 * participation);
                double comboBonus = participation >= 0.5 ? Math.Min(2.5, _maxCombo * 0.05) : 0.0;
                return Math.Clamp(60.0 + 40.0 * Math.Pow(effectiveQ, 0.85) + (effectiveQ > 0.2 ? comboBonus : 0.0), 60.0, 100.0);
            }
            else
            {
                if (_totalExpectedVoiced == 0) return 0.0;
                double pitchAcc = _totalScoredFrames > 0
                    ? Math.Clamp(_totalPracticePitchSum / _totalScoredFrames, 0.0, 1.0)
                    : 0.0;
                return Math.Clamp((0.75 * pitchAcc * warmupFactor + 0.25 * rawCoverage) * 100.0, 0.0, 100.0);
            }
        }

        /// <summary>取得目前總分（委派至 GetFinalScore）。</summary>
        public double GetCurrentScore() => GetFinalScore();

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
            if (absSemitones <= 0.45) return 1.0;
            if (absSemitones <= 1.00) return 1.0 - (absSemitones - 0.45) / (1.00 - 0.45) * (1.0 - 0.72);
            if (absSemitones <= 1.80) return 0.72 - (absSemitones - 1.00) / (1.80 - 1.00) * (0.72 - 0.25);
            if (absSemitones < 2.60) return 0.25 - (absSemitones - 1.80) / (2.60 - 1.80) * 0.25;
            return 0.0;
        }

        private static double ComputePracticeFrameQuality(double absSemitones)
        {
            if (absSemitones <= 0.30) return 1.0;
            if (absSemitones <= 0.75) return 1.0 - (absSemitones - 0.30) / (0.75 - 0.30) * (1.0 - 0.65);
            if (absSemitones <= 1.40) return 0.65 - (absSemitones - 0.75) / (1.40 - 0.75) * (0.65 - 0.20);
            if (absSemitones < 2.00) return 0.20 - (absSemitones - 1.40) / (2.00 - 1.40) * 0.20;
            return 0.0;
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
            double liveScore = GetLiveScore();
            double scoreDelta = Math.Round(liveScore - _previousLiveScore, 1);
            _previousLiveScore = liveScore;

            double finalScore = GetFinalScore();
            double rawCoverage = _totalExpectedVoiced > 0
                ? Math.Clamp((double)_totalMatchedTiming / _totalExpectedVoiced, 0.0, 1.0)
                : 0.0;
            bool hasStartedSinging = _totalMatchedTiming >= Math.Min(12, Math.Max(3, _referenceVoicedCount / 4));

            double pitchAcc = _totalScoredFrames > 0
                ? (Mode == PitchScoringMode.Fun ? _totalFunPitchSum / _totalScoredFrames : _totalPracticePitchSum / _totalScoredFrames) * 100.0
                : 0.0;
            double timingAcc = _totalExpectedVoiced > 0
                ? (double)_totalMatchedTiming / _totalExpectedVoiced * 100.0
                : 0.0;

            double phraseScore = finalScore;
            if (_activePhraseIdx >= 0 && _activePhraseIdx < _phrases.Count)
            {
                var p = _phrases[_activePhraseIdx];
                phraseScore = ComputeModeScore(
                    p.FunPitchSum, p.PracticePitchSum, p.ScoredFrames,
                    p.MatchedTimingFrames, p.ExpectedVoicedFrames, Mode);
            }

            return new LiveScoreSnapshot(
                Math.Round(liveScore, 1),
                Math.Round(phraseScore, 1),
                Math.Round(pitchAcc, 1),
                Math.Round(timingAcc, 1),
                Math.Round(centsError, 1),
                isOnPitch,
                Mode,
                _currentCombo,
                _maxCombo,
                _lastRatingTag,
                _ratingEventId,
                Math.Round(finalScore, 1),
                Math.Round(rawCoverage * 100.0, 1),
                hasStartedSinging,
                scoreDelta);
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

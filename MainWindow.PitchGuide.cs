using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using NAudio.Wave;
using UltimateKtv.Infrastructure;
using UltimateKtv.Playback;

namespace UltimateKtv
{
    public partial class MainWindow
    {
        private const float LiveMicMinRms = 0.028f;
        private const double LiveMicMinConfidence = 0.68;
        private const int MinConsecutiveVoicedFrames = 8;

        private readonly PitchScorer _pitchScorer = new() { Mode = PitchScoringMode.Fun };
        private readonly YinPitchDetector _yinDetector = new(minRms: LiveMicMinRms);

        private readonly object _micPitchLock = new();
        private readonly float[] _micRingBuffer = new float[YinPitchDetector.DefaultWindowSize];
        private int _micRingCount;
        private int _consecutiveVoicedFrames;
        private double _latestMicF0Hz;
        private double _latestMicConfidence;
        private long _latestMicTickMs;
        private double _lastPlaybackTimeMs;
        private double _lastKnownPlayerPosMs;
        private long _lastKnownPlayerPosTick;
        private double _lastPitchAcc;
        private double _lastCoverage;
        private int _lastMaxCombo;
        private DispatcherTimer? _pitchAnimTimer;
        private bool _pitchGuideInitialized;
        private bool _pitchTrackLoaded;
        private WaveInEvent? _standaloneMic;

        private void StartStandaloneMicIfNeeded()
        {
            if (_standaloneMic != null) return;
            if (WaveInEvent.DeviceCount <= 0) return;

            try
            {
                var mic = new WaveInEvent
                {
                    WaveFormat = new WaveFormat(44100, 16, 1),
                    BufferMilliseconds = 30
                };
                mic.DataAvailable += (_, e) =>
                {
                    if (!RecordingManager.Instance.IsRecording)
                    {
                        OnMicAudioCapturedForPitch(e.Buffer, e.BytesRecorded, mic.WaveFormat);
                    }
                };
                mic.StartRecording();
                _standaloneMic = mic;
                AppLogger.Log("[PitchGuide] Standalone mic monitoring started (44.1kHz mono).");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("[PitchGuide] Failed to start standalone mic monitoring", ex);
            }
        }

        private void StopStandaloneMic()
        {
            var mic = _standaloneMic;
            _standaloneMic = null;
            if (mic == null) return;
            try { mic.StopRecording(); } catch { }
            try { mic.Dispose(); } catch { }
        }

        private void InitializePitchGuide()
        {
            if (_pitchGuideInitialized) return;
            _pitchGuideInitialized = true;

            RecordingManager.Instance.MicAudioCaptured += OnMicAudioCapturedForPitch;
            AiSidecarClient.Instance.PitchCompleted += OnAiSidecarPitchCompleted;
            AiSidecarClient.Instance.SongCompleted += OnAiSidecarSongCompletedForUi;
            InitializeDuetAutoSwitch();
        }

        private void StartPitchGuideForSong(string? filePath)
        {
            _pitchTrackLoaded = false;
            _pitchAnimTimer?.Stop();
            _lastKnownPlayerPosMs = 0.0;
            _lastKnownPlayerPosTick = 0;
            _lastPitchAcc = 0.0;
            _lastCoverage = 0.0;
            _lastMaxCombo = 0;
            _yinDetector.Reset();
            _pitchScorer.ResetScore();
            ResetMicPitchBuffer();

            _videoDisplayWindow?.HideScoreSummary();
            _videoDisplayWindow?.PitchGuideOverlay.Clear();
            ktvPlayer?.SetStageTheme(SettingsManager.Instance.CurrentSettings.YoutubeStageTheme);
            if (_videoDisplayWindow != null)
            {
                _videoDisplayWindow.PitchGuideOverlay.IsEnabled = false;
            }

            UpdateAiCornerBadgeForSong(filePath);
            StartDuetForSong(filePath);

            if (string.IsNullOrWhiteSpace(filePath)) return;

            string pitchPath = Path.ChangeExtension(filePath, ".pitch");
            if (File.Exists(pitchPath))
            {
                TryLoadPitchTrackIntoOverlay(pitchPath);
            }
        }

        private void UpdateAiCornerBadgeForSong(string? filePath)
        {
            if (_videoDisplayWindow == null) return;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                _videoDisplayWindow.HideAiCornerStatus();
                return;
            }

            bool hasLyrics =
                File.Exists(Path.ChangeExtension(filePath, ".ass")) ||
                File.Exists(Path.ChangeExtension(filePath, ".lrc")) ||
                File.Exists(Path.ChangeExtension(filePath, ".srt"));

            if (hasLyrics)
            {
                _videoDisplayWindow.HideAiCornerStatus();
            }
            else
            {
                string rawTitle = !string.IsNullOrWhiteSpace(_playback?.Current?.SongName)
                    ? _playback.Current.SongName
                    : Path.GetFileNameWithoutExtension(filePath);
                string shortTitle = FormatShortSongTitle(rawTitle);
                _videoDisplayWindow.ShowAiCornerStatus($"⏳ AI 歌詞生成中：{shortTitle}");
            }
        }

        private void OnAiSidecarSongCompletedForUi(string videoPath, string? assPath)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (string.IsNullOrWhiteSpace(PlayingFilePath)) return;

                bool isCurrentSong;
                try
                {
                    isCurrentSong = string.Equals(
                        Path.GetFullPath(PlayingFilePath),
                        Path.GetFullPath(videoPath),
                        StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    isCurrentSong = string.Equals(PlayingFilePath, videoPath, StringComparison.OrdinalIgnoreCase);
                }

                if (!isCurrentSong) return;

                if (!string.IsNullOrWhiteSpace(assPath) && File.Exists(assPath))
                {
                    _videoDisplayWindow?.HideAiCornerStatus();
                }

                // 若剛完成 AI 分析且尚未載入合唱段落，嘗試載入並顯示合唱選角列
                TryReloadDuetSegmentsIfMissing(PlayingFilePath);
            });
        }

        private void OnAiSidecarPitchCompleted(string videoPath, string? pitchPath)
        {
            if (string.IsNullOrWhiteSpace(pitchPath) || !File.Exists(pitchPath)) return;

            Dispatcher.BeginInvoke(() =>
            {
                if (string.IsNullOrWhiteSpace(PlayingFilePath)) return;

                bool isCurrentSong;
                try
                {
                    isCurrentSong = string.Equals(
                        Path.GetFullPath(PlayingFilePath),
                        Path.GetFullPath(videoPath),
                        StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    isCurrentSong = string.Equals(PlayingFilePath, videoPath, StringComparison.OrdinalIgnoreCase);
                }

                if (!isCurrentSong) return;

                TryLoadPitchTrackIntoOverlay(pitchPath);
            });
        }

        private void TryLoadPitchTrackIntoOverlay(string pitchPath)
        {
            if (_videoDisplayWindow == null) return;
            if (!_pitchScorer.LoadReferenceFromFile(pitchPath)) return;

            _pitchTrackLoaded = true;
            _videoDisplayWindow.PitchGuideOverlay.LoadReference(_pitchScorer.ReferenceTrack);
            _videoDisplayWindow.PitchGuideOverlay.IsEnabled = true;
            StartStandaloneMicIfNeeded();
            EnsurePitchAnimTimerRunning();
            UpdatePitchGuide(Volatile.Read(ref _lastPlaybackTimeMs));
            AppLogger.Log($"[PitchGuide] Loaded {_pitchScorer.ReferenceTrack.Count} reference frames from '{pitchPath}'");
        }

        private void EnsurePitchAnimTimerRunning()
        {
            if (_pitchAnimTimer == null)
            {
                _pitchAnimTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(45)
                };
                _pitchAnimTimer.Tick += PitchAnimTimer_Tick;
            }
            if (!_pitchAnimTimer.IsEnabled)
            {
                _pitchAnimTimer.Start();
            }
        }

        private void PitchAnimTimer_Tick(object? sender, EventArgs e)
        {
            if (_videoDisplayWindow == null) return;

            if (_pitchTrackLoaded && ktvPlayer != null && ktvPlayer.IsPlaying)
            {
                double interpMs = _lastKnownPlayerPosMs + Math.Clamp(Environment.TickCount64 - _lastKnownPlayerPosTick, 0, 140);
                _videoDisplayWindow.PitchGuideOverlay.AnimateTick(interpMs);
            }
            else if (_videoDisplayWindow.PitchGuideOverlay.IsPreviewActive)
            {
                double interpMs = _lastKnownPlayerPosMs + Math.Clamp(Environment.TickCount64 - _lastKnownPlayerPosTick, 0, 140);
                _videoDisplayWindow.PitchGuideOverlay.AnimateTick(interpMs);
            }
            else if (!_pitchTrackLoaded)
            {
                _pitchAnimTimer?.Stop();
            }
        }

        public void TriggerPreviewPitchFx()
        {
            if (_videoDisplayWindow == null) return;
            _videoDisplayWindow.PitchGuideOverlay.IsEnabled = true;
            _videoDisplayWindow.PitchGuideOverlay.TriggerPreviewBurst(92.0, "PERFECT!!", 18);
            EnsurePitchAnimTimerRunning();
        }

        public double GetSubtitleDelay()
        {
            if (!Dispatcher.CheckAccess())
                return Dispatcher.Invoke(GetSubtitleDelay);
            return ktvPlayer?.GetSubtitleDelay() ?? 0.0;
        }

        public double AdjustSubtitleDelay(double deltaSeconds)
        {
            if (!Dispatcher.CheckAccess())
                return Dispatcher.Invoke(() => AdjustSubtitleDelay(deltaSeconds));

            if (ktvPlayer == null) return 0.0;
            double updated;
            if (Math.Abs(deltaSeconds) < 1e-9)
            {
                ktvPlayer.SetSubtitleDelay(0.0);
                updated = 0.0;
            }
            else
            {
                updated = ktvPlayer.AdjustSubtitleDelay(deltaSeconds);
            }
            _videoDisplayWindow?.ShowSubtitleDelayToast(updated);
            return updated;
        }

        public void TriggerPreviewScoreSummary()
        {
            if (_videoDisplayWindow == null) return;
            var samplePhrases = new List<PhraseScore>
            {
                new(0,  10000, 16000, 92, 93, 96, 40),
                new(1,  17000, 23000, 88, 87, 94, 42),
                new(2,  24000, 31000, 95, 96, 98, 48),
                new(3,  32000, 38000, 84, 83, 90, 38),
                new(4,  39000, 46000, 74, 72, 85, 44),
                new(5,  52000, 59000, 62, 58, 76, 41),
                new(6,  60000, 67000, 78, 77, 88, 45),
                new(7,  68000, 75000, 91, 92, 95, 46),
                new(8,  76000, 83000, 96, 97, 99, 50),
                new(9,  84000, 91000, 93, 94, 96, 44),
                new(10, 92000, 99000, 86, 85, 92, 43),
                new(11, 100000, 107000, 82, 80, 89, 39),
                new(12, 108000, 115000, 94, 95, 97, 47),
                new(13, 116000, 123000, 97, 98, 99, 49),
                new(14, 124000, 131000, 89, 88, 94, 42),
                new(15, 132000, 139000, 92, 91, 96, 44)
            };
            _videoDisplayWindow.ShowScoreSummary(
                93.0,
                PitchScoringMode.Fun,
                durationMs: 6500,
                pitchAcc: 91.0,
                coverage: 95.0,
                maxCombo: 24,
                phrases: samplePhrases);
        }

        private void UpdatePitchGuide(double currentPositionMs)
        {
            Volatile.Write(ref _lastPlaybackTimeMs, currentPositionMs);
            _lastKnownPlayerPosMs = currentPositionMs;
            _lastKnownPlayerPosTick = Environment.TickCount64;
            UpdateDuetAutoSwitch(currentPositionMs);

            if (!_pitchTrackLoaded || _videoDisplayWindow == null) return;

            double f0 = 0.0;
            double conf = 0.0;
            long now = Environment.TickCount64;
            lock (_micPitchLock)
            {
                if (now - _latestMicTickMs <= 250 && _latestMicConfidence >= LiveMicMinConfidence)
                {
                    f0 = _latestMicF0Hz;
                    conf = _latestMicConfidence;
                }
            }

            var snapshot = _pitchScorer.EvaluateFrame(currentPositionMs, f0, conf);
            _lastPitchAcc = snapshot.PitchAccuracyPercent;
            _lastCoverage = snapshot.CoveragePercent;
            _lastMaxCombo = Math.Max(_lastMaxCombo, snapshot.MaxCombo);
            _videoDisplayWindow.PitchGuideOverlay.Update(
                currentPositionMs,
                f0,
                snapshot,
                _pitchScorer.KeyShiftSemitones);
        }

        private void StopPitchGuideForSong(bool songFinishedNaturally)
        {
            _pitchAnimTimer?.Stop();
            bool shouldShowScore = songFinishedNaturally && _pitchTrackLoaded && _pitchScorer.TotalScoredFrames >= 25;
            double finalScore = shouldShowScore ? _pitchScorer.GetFinalScore() : 0.0;
            IReadOnlyList<PhraseScore>? phrases = shouldShowScore ? _pitchScorer.GetPhraseBreakdown() : null;
            var mode = _pitchScorer.Mode;
            double pitchAcc = _lastPitchAcc;
            double coverage = _lastCoverage;
            int maxCombo = _lastMaxCombo;

            _pitchTrackLoaded = false;
            _yinDetector.Reset();
            ResetMicPitchBuffer();

            if (_videoDisplayWindow != null)
            {
                _videoDisplayWindow.HideAiCornerStatus();
                _videoDisplayWindow.PitchGuideOverlay.IsEnabled = false;
                _videoDisplayWindow.PitchGuideOverlay.Clear();

                if (shouldShowScore)
                {
                    _videoDisplayWindow.ShowScoreSummary(finalScore, mode, durationMs: 6500, pitchAcc: pitchAcc, coverage: coverage, maxCombo: maxCombo, phrases: phrases);
                    AppLogger.Log($"[PitchGuide] Song finished score: {Math.Round(finalScore):F0} ({mode}), acc={pitchAcc:F0}%, cov={coverage:F0}%, maxCombo={maxCombo}, frames={_pitchScorer.TotalScoredFrames}");
                }
            }
            StopDuetForSong();
        }

        private void ResetMicPitchBuffer()
        {
            lock (_micPitchLock)
            {
                Array.Clear(_micRingBuffer, 0, _micRingBuffer.Length);
                _micRingCount = 0;
                _consecutiveVoicedFrames = 0;
                _latestMicF0Hz = 0.0;
                _latestMicConfidence = 0.0;
                _latestMicTickMs = 0;
            }
        }

        private void OnMicAudioCapturedForPitch(byte[] buffer, int bytesRecorded, WaveFormat format)
        {
            if (!_pitchTrackLoaded || bytesRecorded <= 0 || format == null) return;

            int channels = Math.Max(1, format.Channels);
            int bytesPerSample = format.BitsPerSample / 8;
            if (bytesPerSample != 2 && bytesPerSample != 4) return;

            int frameBytes = bytesPerSample * channels;
            int sampleFrames = bytesRecorded / frameBytes;
            if (sampleFrames <= 0) return;

            double f0 = 0.0;
            double conf = 0.0;
            bool ranDetector = false;

            lock (_micPitchLock)
            {
                for (int i = 0; i < sampleFrames; i++)
                {
                    int offset = i * frameBytes;
                    float sample;
                    if (format.Encoding == WaveFormatEncoding.IeeeFloat && bytesPerSample == 4)
                    {
                        sample = BitConverter.ToSingle(buffer, offset);
                    }
                    else if (bytesPerSample == 2)
                    {
                        sample = BitConverter.ToInt16(buffer, offset) / 32768f;
                    }
                    else
                    {
                        sample = 0f;
                    }

                    if (_micRingCount < _micRingBuffer.Length)
                    {
                        _micRingBuffer[_micRingCount++] = sample;
                    }
                    else
                    {
                        // Shift left by hop size when full, then run YIN
                        int hop = YinPitchDetector.DefaultHopSize;
                        Array.Copy(_micRingBuffer, hop, _micRingBuffer, 0, _micRingBuffer.Length - hop);
                        _micRingCount = _micRingBuffer.Length - hop;
                        _micRingBuffer[_micRingCount++] = sample;
                    }

                    if (_micRingCount == _micRingBuffer.Length)
                    {
                        double tsMs = Volatile.Read(ref _lastPlaybackTimeMs);
                        var frame = _yinDetector.DetectRealtimeFrame(_micRingBuffer, format.SampleRate, tsMs);
                        if (frame.F0Hz > 0.0 && frame.Confidence >= LiveMicMinConfidence)
                        {
                            _consecutiveVoicedFrames++;
                            if (_consecutiveVoicedFrames >= MinConsecutiveVoicedFrames)
                            {
                                f0 = frame.F0Hz;
                                conf = frame.Confidence;
                            }
                            else
                            {
                                f0 = 0.0;
                                conf = 0.0;
                            }
                        }
                        else
                        {
                            _consecutiveVoicedFrames = 0;
                            f0 = 0.0;
                            conf = 0.0;
                        }
                        ranDetector = true;

                        int hop = YinPitchDetector.DefaultHopSize;
                        Array.Copy(_micRingBuffer, hop, _micRingBuffer, 0, _micRingBuffer.Length - hop);
                        _micRingCount = _micRingBuffer.Length - hop;
                    }
                }

                if (ranDetector)
                {
                    _latestMicF0Hz = f0;
                    _latestMicConfidence = conf;
                    _latestMicTickMs = Environment.TickCount64;
                }
            }
        }
    }
}

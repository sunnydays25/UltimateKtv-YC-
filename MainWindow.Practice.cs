using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using UltimateKtv.Playback;

namespace UltimateKtv
{
    public partial class MainWindow
    {
        private readonly PracticeController _practiceController = new();
        private PracticeModeWindow? _practiceModeWindow;
        private DispatcherTimer? _practicePollTimer;
        private string _practiceBoundMediaPath = string.Empty;
        private bool _practicePreviewActive;

        private void PracticeModeBtn_Click(object sender, RoutedEventArgs e) => OpenPracticeMode(previewSampleIfEmpty: false);

        /// <summary>開啟 03 練唱模式浮動視窗（非模態，不阻礙主控台與電視畫面）。</summary>
        public void OpenPracticeMode(bool previewSampleIfEmpty = false)
        {
            try
            {
                if (_practiceModeWindow == null)
                {
                    var win = new PracticeModeWindow(
                        _practiceController,
                        seekToSec: sec =>
                        {
                            try
                            {
                                if (ktvPlayer == null || !ktvPlayer.HasVideo) return;
                                long targetTicks = TimeSpan.FromSeconds(Math.Max(0.0, sec)).Ticks;
                                if (ktvPlayer.MediaDuration > 0 && targetTicks >= ktvPlayer.MediaDuration)
                                {
                                    targetTicks = Math.Max(0, ktvPlayer.MediaDuration - TimeSpan.FromMilliseconds(200).Ticks);
                                }
                                ktvPlayer.MediaPosition = targetTicks;
                            }
                            catch (Exception ex)
                            {
                                AppLogger.LogError("[Practice] Seek failed", ex);
                            }
                        },
                        setSpeed: rate =>
                        {
                            try
                            {
                                double clamped = _practiceController.SetPlaybackRate(rate);
                                ktvPlayer?.SetPlaybackRate(clamped);
                            }
                            catch (Exception ex)
                            {
                                AppLogger.LogError("[Practice] SetPlaybackRate failed", ex);
                            }
                        },
                        getSpeed: () =>
                        {
                            try
                            {
                                return ktvPlayer != null ? PracticeController.ClampSpeed(ktvPlayer.GetPlaybackRate()) : _practiceController.PlaybackRate;
                            }
                            catch
                            {
                                return _practiceController.PlaybackRate;
                            }
                        },
                        getEngineName: () => ktvPlayer?.EngineName ?? "Unknown",
                        pauseMain: () =>
                        {
                            try
                            {
                                if (ktvPlayer != null && ktvPlayer.IsPlaying)
                                {
                                    ktvPlayer.Pause();
                                }
                            }
                            catch { }
                        },
                        playMain: () =>
                        {
                            try
                            {
                                if (ktvPlayer != null && ktvPlayer.HasVideo)
                                {
                                    ktvPlayer.Play();
                                }
                            }
                            catch { }
                        },
                        switchToOriginalVocal: () =>
                        {
                            try
                            {
                                if (IsSongPlaybackActive)
                                {
                                    SwitchToVocal();
                                }
                            }
                            catch { }
                        },
                        isMainPlaying: () =>
                        {
                            try { return ktvPlayer != null && ktvPlayer.IsPlaying; }
                            catch { return false; }
                        });

                    win.Owner = this;
                    win.Closed += (_, _) =>
                    {
                        _practicePollTimer?.Stop();
                        _practiceController.SetLoopPhrase(null);
                        _practiceModeWindow = null;
                        _practicePreviewActive = false;
                        _practiceBoundMediaPath = string.Empty;
                    };

                    _practiceModeWindow = win;
                }

                BindPracticeSongIfNeeded(force: true, previewSampleIfEmpty: previewSampleIfEmpty);
                EnsurePracticePollTimerRunning();

                if (!_practiceModeWindow.IsVisible)
                {
                    _practiceModeWindow.Show();
                }
                if (_practiceModeWindow.WindowState == WindowState.Minimized)
                {
                    _practiceModeWindow.WindowState = WindowState.Normal;
                }
                _practiceModeWindow.Activate();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("[Practice] Failed to open PracticeModeWindow", ex);
            }
        }

        /// <summary>供本機 loopback QA 截圖端點呼叫：沒有播放歌曲時自動填入範例句段。</summary>
        public void TriggerPreviewPracticeMode() => OpenPracticeMode(previewSampleIfEmpty: true);

        /// <summary>供手機遙控 API 呼叫調整播放速度，回傳實際套用的合法速度倍率。</summary>
        public double SetPlaybackRateFromRemote(double rate)
        {
            double clamped = _practiceController.SetPlaybackRate(rate);
            try
            {
                ktvPlayer?.SetPlaybackRate(clamped);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("[Practice] Remote SetPlaybackRate failed", ex);
            }

            _practiceModeWindow?.UpdateSpeedDisplay(clamped);
            _practiceModeWindow?.RefreshEngineInfo();
            return clamped;
        }

        /// <summary>取得目前練唱模式與播放速度狀態快照。</summary>
        public object GetPracticeState()
        {
            string engine = ktvPlayer?.EngineName ?? "Unknown";
            bool supportsSpeed = engine.Contains("mpv", StringComparison.OrdinalIgnoreCase);
            double speed = supportsSpeed && ktvPlayer != null
                ? PracticeController.ClampSpeed(ktvPlayer.GetPlaybackRate())
                : _practiceController.PlaybackRate;
            var loopPhrase = _practiceController.CurrentLoopPhrase;

            return new
            {
                isOpen = _practiceModeWindow != null,
                songTitle = _playingSongData?.Name ?? _practiceController.SongTitle,
                mediaPath = string.IsNullOrEmpty(PlayingFilePath) ? null : PlayingFilePath,
                engine,
                supportsSpeed,
                speed,
                loopPhraseIndex = _practiceController.LoopPhraseIndex,
                phraseCount = _practiceController.Phrases.Count,
                currentPhraseText = loopPhrase?.Text ?? string.Empty
            };
        }

        private void EnsurePracticePollTimerRunning()
        {
            if (_practicePollTimer == null)
            {
                _practicePollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                _practicePollTimer.Tick += PracticePollTimer_Tick;
            }

            if (!_practicePollTimer.IsEnabled)
            {
                _practicePollTimer.Start();
            }
        }

        private void PracticePollTimer_Tick(object? sender, EventArgs e)
        {
            if (_practiceModeWindow == null)
            {
                _practicePollTimer?.Stop();
                return;
            }

            string currentPath = PlayingFilePath ?? string.Empty;
            if (!string.Equals(currentPath, _practiceBoundMediaPath, StringComparison.OrdinalIgnoreCase))
            {
                BindPracticeSongIfNeeded(force: true, previewSampleIfEmpty: _practicePreviewActive && string.IsNullOrEmpty(currentPath));
            }

            if (ktvPlayer == null || !ktvPlayer.HasVideo) return;

            double posSec = TimeSpan.FromTicks(Math.Max(0, ktvPlayer.MediaPosition)).TotalSeconds;
            _practiceModeWindow.UpdatePlaybackPosition(posSec);

            if (ktvPlayer.IsPlaying && _practiceController.ShouldLoopBack(posSec, out double restartSec))
            {
                long targetTicks = TimeSpan.FromSeconds(Math.Max(0.0, restartSec)).Ticks;
                try
                {
                    ktvPlayer.MediaPosition = targetTicks;
                }
                catch { }
            }
        }

        private void BindPracticeSongIfNeeded(bool force, bool previewSampleIfEmpty)
        {
            if (_practiceModeWindow == null) return;

            string currentPath = PlayingFilePath ?? string.Empty;
            if (!force && string.Equals(currentPath, _practiceBoundMediaPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _practiceBoundMediaPath = currentPath;
            string songTitle = _playingSongData?.Name ?? (string.IsNullOrEmpty(currentPath) ? string.Empty : Path.GetFileNameWithoutExtension(currentPath));

            var phrases = string.IsNullOrEmpty(currentPath)
                ? new System.Collections.Generic.List<PracticePhrase>()
                : PracticeController.LoadPhrasesForMedia(currentPath);

            bool isPreview = false;
            if (phrases.Count == 0 && previewSampleIfEmpty && string.IsNullOrEmpty(currentPath))
            {
                phrases = PracticeController.CreateSamplePhrases();
                isPreview = true;
            }

            _practicePreviewActive = isPreview;
            _practiceController.SetSongContext(
                mediaPath: string.IsNullOrEmpty(currentPath) ? null : currentPath,
                songTitle: songTitle,
                phrases: phrases);

            _practiceModeWindow.BindSong(
                mediaPath: string.IsNullOrEmpty(currentPath) ? null : currentPath,
                songTitle: songTitle,
                isPreviewMode: isPreview);
        }
    }
}

using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;
using UltimateKtv.Playback;

namespace UltimateKtv
{
    /// <summary>
    /// 03 練唱模式浮動非模態視窗：單句循環、倍速練習、本機錄音與原唱/自己對比回放、練唱筆記。
    /// </summary>
    public partial class PracticeModeWindow : Window
    {
        public sealed class PracticePhraseItem : INotifyPropertyChanged
        {
            private bool _isLoopTarget;
            private bool _isCurrent;

            private static readonly Brush DefaultTextBrush = CreateFrozenBrush(Color.FromRgb(0xE8, 0xEA, 0xF0));
            private static readonly Brush ActiveTextBrush = CreateFrozenBrush(Color.FromRgb(0xFF, 0xE0, 0x82));
            private static readonly Brush LoopTextBrush = CreateFrozenBrush(Color.FromRgb(0xFF, 0xCA, 0x28));

            public PracticePhraseItem(PracticePhrase phrase)
            {
                Phrase = phrase;
                TimeLabel = FormatTime(phrase.StartSec);
            }

            public PracticePhrase Phrase { get; }
            public int Index => Phrase.Index;
            public string TimeLabel { get; }
            public string Text => Phrase.Text;

            public bool IsLoopTarget
            {
                get => _isLoopTarget;
                set
                {
                    if (_isLoopTarget == value) return;
                    _isLoopTarget = value;
                    OnPropertyChanged(nameof(IsLoopTarget));
                    OnPropertyChanged(nameof(LoopBadgeVisibility));
                    OnPropertyChanged(nameof(TextBrush));
                }
            }

            public bool IsCurrent
            {
                get => _isCurrent;
                set
                {
                    if (_isCurrent == value) return;
                    _isCurrent = value;
                    OnPropertyChanged(nameof(IsCurrent));
                    OnPropertyChanged(nameof(TextBrush));
                }
            }

            public Visibility LoopBadgeVisibility => _isLoopTarget ? Visibility.Visible : Visibility.Collapsed;
            public Brush TextBrush => _isLoopTarget ? LoopTextBrush : (_isCurrent ? ActiveTextBrush : DefaultTextBrush);

            public event PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged(string name) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

            private static Brush CreateFrozenBrush(Color color)
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }

            private static string FormatTime(double sec)
            {
                if (sec < 0) sec = 0;
                var ts = TimeSpan.FromSeconds(sec);
                return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 100}";
            }
        }

        private static readonly Brush GoldFill = Freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x2E, 0x12)));
        private static readonly Brush GoldBorder = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x07)));
        private static readonly Brush GoldText = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD5, 0x4F)));
        private static readonly Brush NormalFill = Freeze(new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x36)));
        private static readonly Brush NormalBorder = Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x54)));
        private static readonly Brush NormalText = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF5)));

        private readonly PracticeController _controller;
        private readonly Action<double> _seekToSec;
        private readonly Action<double> _setSpeed;
        private readonly Func<double> _getSpeed;
        private readonly Func<string> _getEngineName;
        private readonly Action _pauseMain;
        private readonly Action _playMain;
        private readonly Action _switchToOriginalVocal;
        private readonly Func<bool> _isMainPlaying;
        private readonly Action<bool>? _onLoopStateChanged;

        private readonly ObservableCollection<PracticePhraseItem> _phraseItems = new();
        private readonly DispatcherTimer _notesSaveTimer;

        private bool _suppressSelectionChanged;
        private bool _suppressNotesChanged;
        private bool _notesDirty;
        private bool _isPreviewMode;
        private int _currentActiveIndex = -1;

        private WaveInEvent? _waveIn;
        private WaveFileWriter? _waveWriter;
        private WaveOutEvent? _waveOut;
        private WaveFileReader? _waveReader;
        private bool _isRecording;
        private bool _isReplayingSelf;
        private string? _recordedWavPath;

        private static string TempPracticeDir => Path.Combine(Path.GetTempPath(), "UltimateKtv_Practice");
        private static string TempPhraseWavPath => Path.Combine(TempPracticeDir, "phrase_latest.wav");

        public PracticeModeWindow(
            PracticeController controller,
            Action<double> seekToSec,
            Action<double> setSpeed,
            Func<double> getSpeed,
            Func<string> getEngineName,
            Action pauseMain,
            Action playMain,
            Action switchToOriginalVocal,
            Func<bool> isMainPlaying,
            Action<bool>? onLoopStateChanged = null)
        {
            InitializeComponent();

            _controller = controller;
            _seekToSec = seekToSec;
            _setSpeed = setSpeed;
            _getSpeed = getSpeed;
            _getEngineName = getEngineName;
            _pauseMain = pauseMain;
            _playMain = playMain;
            _switchToOriginalVocal = switchToOriginalVocal;
            _isMainPlaying = isMainPlaying;
            _onLoopStateChanged = onLoopStateChanged;

            PhraseListBox.ItemsSource = _phraseItems;

            _notesSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _notesSaveTimer.Tick += (_, _) =>
            {
                _notesSaveTimer.Stop();
                SaveNotesIfDirty(explicitAction: false);
            };

            RefreshEngineInfo();
            UpdateSpeedDisplay(_getSpeed());
        }

        public void BindSong(string? mediaPath, string? songTitle, bool isPreviewMode)
        {
            // Flush notes for previous song and clean up audio buffers before switching.
            SaveNotesIfDirty(explicitAction: false);
            StopRecording(updateUi: false);
            StopSelfPlayback(updateUi: false);
            DeleteTempRecordingFile();

            _isPreviewMode = isPreviewMode;
            PreviewBadge.Visibility = isPreviewMode ? Visibility.Visible : Visibility.Collapsed;

            string displayTitle = !string.IsNullOrWhiteSpace(songTitle)
                ? songTitle
                : (isPreviewMode ? "範例練習曲（尚未載入歌曲）" : "尚未播放歌曲");
            SongTitleText.Text = displayTitle;

            _phraseItems.Clear();
            foreach (var p in _controller.Phrases)
            {
                _phraseItems.Add(new PracticePhraseItem(p));
            }

            PhraseCountText.Text = $"{_phraseItems.Count} 句";
            EmptyPhrasesText.Visibility = _phraseItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            PhraseListBox.Visibility = _phraseItems.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            _suppressNotesChanged = true;
            try
            {
                NotesTextBox.Text = _controller.Notes.Notes ?? string.Empty;
                _notesDirty = false;
                NotesStatusText.Text = mediaPath != null
                    ? (File.Exists(PracticeController.GetNotesPath(mediaPath) ?? string.Empty) ? "已載入本機筆記" : "將存於歌曲旁 .practice.json")
                    : "預覽模式（不寫入檔案）";
            }
            finally
            {
                _suppressNotesChanged = false;
            }

            _currentActiveIndex = -1;
            SyncLoopSelectionUi();
            RefreshEngineInfo();
            UpdateSpeedDisplay(_getSpeed());
            UpdateAudioButtons();
        }

        public void RefreshEngineInfo()
        {
            string engine = _getEngineName?.Invoke() ?? "Unknown";
            EngineBadgeText.Text = engine;
            bool supportsSpeed = engine.Contains("mpv", StringComparison.OrdinalIgnoreCase);
            DirectShowNoticeText.Visibility = supportsSpeed ? Visibility.Collapsed : Visibility.Visible;
        }

        public void UpdateSpeedDisplay(double rate)
        {
            double clamped = PracticeController.ClampSpeed(rate);
            SpeedValueText.Text = $"{clamped:0.00}x";

            Button[] buttons = { SpeedBtn050, SpeedBtn075, SpeedBtn100, SpeedBtn125, SpeedBtn150, SpeedBtn200 };
            foreach (var btn in buttons)
            {
                if (btn.Tag is string raw &&
                    double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) &&
                    Math.Abs(val - clamped) < 0.01)
                {
                    btn.Background = GoldFill;
                    btn.BorderBrush = GoldBorder;
                    btn.Foreground = GoldText;
                }
                else
                {
                    btn.Background = NormalFill;
                    btn.BorderBrush = NormalBorder;
                    btn.Foreground = NormalText;
                }
            }
        }

        public void UpdatePlaybackPosition(double positionSec)
        {
            int activeIdx = _controller.FindActivePhraseIndex(positionSec);
            if (activeIdx == _currentActiveIndex) return;

            if (_currentActiveIndex >= 0 && _currentActiveIndex < _phraseItems.Count)
            {
                _phraseItems[_currentActiveIndex].IsCurrent = false;
            }

            _currentActiveIndex = activeIdx;
            if (_currentActiveIndex >= 0 && _currentActiveIndex < _phraseItems.Count)
            {
                var item = _phraseItems[_currentActiveIndex];
                item.IsCurrent = true;
                if (!_controller.LoopPhraseIndex.HasValue)
                {
                    PhraseListBox.ScrollIntoView(item);
                }
            }
        }

        private void SpeedBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string raw) return;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double rate)) return;

            double clamped = _controller.SetPlaybackRate(rate);
            _setSpeed(clamped);
            UpdateSpeedDisplay(clamped);
            RefreshEngineInfo();
        }

        private void PhraseListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelectionChanged) return;
            if (PhraseListBox.SelectedItem is not PracticePhraseItem item) return;

            JumpAndLoopPhrase(item.Index);
        }

        private void PrevPhraseBtn_Click(object sender, RoutedEventArgs e)
        {
            var phrase = _controller.MoveLoopPhrase(-1);
            if (phrase == null) return;
            JumpToCurrentLoopPhrase();
        }

        private void ReplayPhraseBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_controller.Phrases.Count == 0) return;

            if (!_controller.LoopPhraseIndex.HasValue)
            {
                int fallbackIdx = _currentActiveIndex >= 0 ? _currentActiveIndex : 0;
                _controller.SetLoopPhrase(fallbackIdx);
            }

            JumpToCurrentLoopPhrase();
        }

        private void NextPhraseBtn_Click(object sender, RoutedEventArgs e)
        {
            var phrase = _controller.MoveLoopPhrase(1);
            if (phrase == null) return;
            JumpToCurrentLoopPhrase();
        }

        private void StopLoopBtn_Click(object sender, RoutedEventArgs e)
        {
            _controller.SetLoopPhrase(null);
            SyncLoopSelectionUi();
            _onLoopStateChanged?.Invoke(false);
        }

        private void JumpAndLoopPhrase(int index)
        {
            _controller.SetLoopPhrase(index);
            JumpToCurrentLoopPhrase();
        }

        private void JumpToCurrentLoopPhrase()
        {
            var phrase = _controller.CurrentLoopPhrase;
            SyncLoopSelectionUi();
            if (phrase == null) return;

            StopSelfPlayback(updateUi: false);
            _controller.NotifyManualSeek(Environment.TickCount64 / 1000.0);
            if (!_isPreviewMode || _isMainPlaying())
            {
                _seekToSec(phrase.StartSec);
            }
            _onLoopStateChanged?.Invoke(true);
            UpdateAudioButtons();
        }

        private void SyncLoopSelectionUi()
        {
            int? loopIdx = _controller.LoopPhraseIndex;
            for (int i = 0; i < _phraseItems.Count; i++)
            {
                _phraseItems[i].IsLoopTarget = loopIdx.HasValue && i == loopIdx.Value;
            }

            _suppressSelectionChanged = true;
            try
            {
                if (loopIdx is int idx && idx >= 0 && idx < _phraseItems.Count)
                {
                    PhraseListBox.SelectedIndex = idx;
                    PhraseListBox.ScrollIntoView(_phraseItems[idx]);
                    LoopStatusText.Text = $"循環第 {idx + 1} 句";
                    LoopStatusText.Foreground = GoldText;
                }
                else
                {
                    PhraseListBox.SelectedIndex = -1;
                    LoopStatusText.Text = "未開啟循環";
                    LoopStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xB4));
                }
            }
            finally
            {
                _suppressSelectionChanged = false;
            }
        }

        private void RecordBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_isRecording)
            {
                StopRecording(updateUi: true);
                return;
            }

            StartRecording();
        }

        private void StartRecording()
        {
            StopSelfPlayback(updateUi: false);

            try
            {
                if (WaveInEvent.DeviceCount <= 0)
                {
                    AudioStatusText.Text = "找不到可用麥克風裝置，請確認麥克風已接上並允許存取。";
                    return;
                }

                Directory.CreateDirectory(TempPracticeDir);
                DeleteTempRecordingFile();

                var format = new WaveFormat(16000, 16, 1);
                var writer = new WaveFileWriter(TempPhraseWavPath, format);
                var waveIn = new WaveInEvent
                {
                    WaveFormat = format,
                    BufferMilliseconds = 50
                };

                waveIn.DataAvailable += (_, args) =>
                {
                    try
                    {
                        writer.Write(args.Buffer, 0, args.BytesRecorded);
                    }
                    catch { }
                };

                waveIn.RecordingStopped += (_, args) =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (args.Exception != null)
                        {
                            AudioStatusText.Text = $"錄音中斷：{args.Exception.Message}";
                        }
                        FinalizeRecordingResources();
                        UpdateAudioButtons();
                    });
                };

                _waveWriter = writer;
                _waveIn = waveIn;
                _isRecording = true;
                waveIn.StartRecording();

                AudioStatusText.Text = "錄音中… 唱完這句後再按「停止錄音」。";
                UpdateAudioButtons();
            }
            catch (Exception ex)
            {
                FinalizeRecordingResources();
                AudioStatusText.Text = $"無法啟動錄音：{ex.Message}";
                UpdateAudioButtons();
            }
        }

        private void StopRecording(bool updateUi)
        {
            if (!_isRecording && _waveIn == null) return;

            try
            {
                _waveIn?.StopRecording();
            }
            catch { }

            FinalizeRecordingResources();
            if (updateUi)
            {
                AudioStatusText.Text = HasRecordedWav()
                    ? "錄音完成！可點「聽自己」或「聽原唱」比對。"
                    : "已停止錄音。";
                UpdateAudioButtons();
            }
        }

        private void FinalizeRecordingResources()
        {
            var waveIn = _waveIn;
            _waveIn = null;
            try { waveIn?.Dispose(); } catch { }

            var writer = _waveWriter;
            _waveWriter = null;
            try { writer?.Flush(); } catch { }
            try { writer?.Dispose(); } catch { }

            _isRecording = false;
            if (File.Exists(TempPhraseWavPath))
            {
                var info = new FileInfo(TempPhraseWavPath);
                if (info.Length > 44)
                {
                    _recordedWavPath = TempPhraseWavPath;
                }
            }
        }

        private void PlaySelfBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_isReplayingSelf)
            {
                StopSelfPlayback(updateUi: true);
                return;
            }

            if (_isRecording)
            {
                StopRecording(updateUi: false);
            }

            if (!HasRecordedWav())
            {
                AudioStatusText.Text = "尚無錄音檔，請先按「錄製這句」。";
                UpdateAudioButtons();
                return;
            }

            try
            {
                if (_isMainPlaying())
                {
                    _pauseMain();
                }

                var reader = new WaveFileReader(_recordedWavPath!);
                var waveOut = new WaveOutEvent();
                waveOut.PlaybackStopped += (_, _) =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        DisposePlaybackResources();
                        if (!_isRecording)
                        {
                            AudioStatusText.Text = "自己錄音回放完畢。";
                        }
                        UpdateAudioButtons();
                    });
                };

                _waveReader = reader;
                _waveOut = waveOut;
                _isReplayingSelf = true;
                waveOut.Init(reader);
                waveOut.Play();
                AudioStatusText.Text = "正在回放自己的錄音（已暫停原曲）。";
                UpdateAudioButtons();
            }
            catch (Exception ex)
            {
                DisposePlaybackResources();
                AudioStatusText.Text = $"回放失敗：{ex.Message}";
                UpdateAudioButtons();
            }
        }

        private void StopSelfPlayback(bool updateUi)
        {
            if (!_isReplayingSelf && _waveOut == null) return;
            try
            {
                _waveOut?.Stop();
            }
            catch { }

            DisposePlaybackResources();
            if (updateUi)
            {
                AudioStatusText.Text = "已停止回放。";
                UpdateAudioButtons();
            }
        }

        private void DisposePlaybackResources()
        {
            var waveOut = _waveOut;
            _waveOut = null;
            try { waveOut?.Dispose(); } catch { }

            var reader = _waveReader;
            _waveReader = null;
            try { reader?.Dispose(); } catch { }

            _isReplayingSelf = false;
        }

        private void PlayOriginalBtn_Click(object sender, RoutedEventArgs e)
        {
            StopRecording(updateUi: false);
            StopSelfPlayback(updateUi: false);

            var phrase = _controller.CurrentLoopPhrase;
            if (phrase == null && _currentActiveIndex >= 0 && _currentActiveIndex < _controller.Phrases.Count)
            {
                phrase = _controller.Phrases[_currentActiveIndex];
            }

            if (phrase != null)
            {
                _controller.NotifyManualSeek(Environment.TickCount64 / 1000.0);
                _seekToSec(phrase.StartSec);
            }

            _switchToOriginalVocal();
            _playMain();
            AudioStatusText.Text = phrase != null
                ? $"正在播放原唱（自 {TimeSpan.FromSeconds(phrase.StartSec):mm\\:ss} 起）。"
                : "正在播放原唱。";
            UpdateAudioButtons();
        }

        private bool HasRecordedWav() =>
            !string.IsNullOrEmpty(_recordedWavPath) && File.Exists(_recordedWavPath);

        private void UpdateAudioButtons()
        {
            RecordBtn.Content = _isRecording ? "停止錄音" : "錄製這句";
            PlaySelfBtn.Content = _isReplayingSelf ? "停止回放" : "聽自己";
            PlaySelfBtn.IsEnabled = HasRecordedWav() || _isReplayingSelf;
        }

        private void DeleteTempRecordingFile()
        {
            _recordedWavPath = null;
            try
            {
                if (File.Exists(TempPhraseWavPath))
                {
                    File.Delete(TempPhraseWavPath);
                }
            }
            catch { }
        }

        private void NotesTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressNotesChanged) return;
            _notesDirty = true;
            _notesSaveTimer.Stop();
            _notesSaveTimer.Start();
            NotesStatusText.Text = "未儲存變更…";
        }

        private void SaveNotesBtn_Click(object sender, RoutedEventArgs e)
        {
            _notesSaveTimer.Stop();
            SaveNotesIfDirty(explicitAction: true);
        }

        private void SaveNotesIfDirty(bool explicitAction)
        {
            if (!_notesDirty && !explicitAction) return;

            _controller.Notes.Notes = NotesTextBox.Text ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(_controller.SongTitle))
            {
                _controller.Notes.SongTitle = _controller.SongTitle;
            }

            if (string.IsNullOrWhiteSpace(_controller.MediaPath))
            {
                _notesDirty = false;
                NotesStatusText.Text = "目前無實體歌曲，筆記暫存於記憶體";
                return;
            }

            bool ok = PracticeController.SaveNotes(_controller.MediaPath, _controller.Notes);
            if (ok)
            {
                _notesDirty = false;
                NotesStatusText.Text = $"已儲存 {DateTime.Now:HH:mm:ss}";
            }
            else
            {
                NotesStatusText.Text = "筆記儲存失敗（請檢查資料夾權限）";
            }
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            _notesSaveTimer.Stop();
            SaveNotesIfDirty(explicitAction: false);
            StopRecording(updateUi: false);
            StopSelfPlayback(updateUi: false);
            DeleteTempRecordingFile();

            try
            {
                if (Directory.Exists(TempPracticeDir) && Directory.GetFileSystemEntries(TempPracticeDir).Length == 0)
                {
                    Directory.Delete(TempPracticeDir);
                }
            }
            catch { }
        }

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}

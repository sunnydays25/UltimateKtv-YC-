using System;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Runtime.InteropServices;

namespace UltimateKtv
{
    public partial class VideoDisplayWindow : Window
    {
        public int TargetMonitorIndex { get; set; } = 1; // Default to second monitor
        public MainWindow? OwnerWindow { get; set; }
        
        // Win32 API for multi-monitor support
        [DllImport("user32.dll")]
        static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, EnumMonitorsDelegate lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll")]
        static extern bool GetMonitorInfo(IntPtr hmon, ref MONITORINFO lpmi);

        // DPI awareness APIs for proper scaling support
        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        // Store monitor handles for DPI lookup
        private static System.Collections.Generic.Dictionary<int, IntPtr> _monitorHandles = new System.Collections.Generic.Dictionary<int, IntPtr>();

        delegate bool EnumMonitorsDelegate(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private static System.Collections.Generic.List<MONITORINFO> _monitors = new System.Collections.Generic.List<MONITORINFO>();
        private static bool _monitorsInitialized = false; // Cache flag to avoid redundant Win32 API calls
        
        /// <summary>
        /// Refreshes the cached monitor list. Call this when display configuration may have changed.
        /// </summary>
        public static void RefreshMonitors()
        {
            _monitorsInitialized = false;
            _monitorHandles.Clear();
            GetMonitors(); // Re-enumerate monitors
        }
        
        public VideoDisplayWindow()
        {
            InitializeComponent();
            this.Loaded += VideoDisplayWindow_Loaded;
            this.Closing += VideoDisplayWindow_Closing;
        }

        private void VideoDisplayWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // MoveToTargetMonitor is now called before Show() to avoid appearing on primary display first
            System.Diagnostics.Debug.WriteLine("VideoDisplayWindow loaded - position should already be set");
        }

        private void VideoContainer_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && OwnerWindow != null && OwnerWindow.IsSingleMonitorMode)
            {
                System.Diagnostics.Debug.WriteLine("Single monitor mode: Returning to ConsoleWindow (VideoDisplayWindow stays open).");
                
                // Restore cursor visibility when returning to ConsoleWindow
                System.Windows.Input.Mouse.OverrideCursor = null;

                OwnerWindow.ShowFromVideoWindow();
            }
        }

        private void VideoDisplayWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            // Hide instead of close to allow reuse
            e.Cancel = true;
            this.Hide();
            ClearMediaPlayer();
        }

        public void UpdateLyrics(string text, Visibility visibility)
        {
            if (LrcTextBlock != null)
            {
                LrcTextBlock.Text = text;
                LrcTextBlock.Visibility = visibility;
                UpdateOsdLyrics();
                System.Diagnostics.Debug.WriteLine($"[LRC Window] Updating: Text='{text}', Vis={visibility}");
                if (!string.IsNullOrEmpty(text))
                {
                    AppLogger.Log($"[LRC Window] Displaying: {text}");
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("[LRC Window] LrcTextBlock is NULL!");
            }
        }

        private ITvOverlay? _tvOverlay;
        /// <summary>
        /// .srt 字幕要沿用的 LRC 歌詞外觀 (字型、字級、顏色、粗體、陰影、底部距離)，以佔電視畫面高度的比例表示。
        /// </summary>
        public SubtitleStyle GetPlainSubtitleStyle()
        {
            double height = ActualHeight > 0 ? ActualHeight : (Height > 0 ? Height : 1080);
            // FontFamily.Source 可能是「A, B」或「./Fonts/#Name」：取第一個字型的名稱
            string family = LrcTextBlock.FontFamily?.Source ?? "";
            family = family.Split(',')[0];
            int hash = family.LastIndexOf('#');
            if (hash >= 0) family = family.Substring(hash + 1);
            family = family.Trim();
            if (family.Length == 0) family = "Microsoft JhengHei";

            // WPF 的 FontSize 是 em 大小；ASS/GDI (libass、VSFilter) 的字級是字格高度 (上緣到下緣)，要乘上字型的比例才一樣大
            double cellHeight = 1.0;
            var typeface = new Typeface(LrcTextBlock.FontFamily, LrcTextBlock.FontStyle, LrcTextBlock.FontWeight, LrcTextBlock.FontStretch);
            if (typeface.TryGetGlyphTypeface(out GlyphTypeface glyphs) && glyphs.Height > 0.5 && glyphs.Height < 3)
                cellHeight = glyphs.Height;

            var effect = LrcTextBlock.Effect as DropShadowEffect;
            return new SubtitleStyle(
                family,
                LrcTextBlock.FontSize * cellHeight / height,
                LrcTextBlock.Margin.Bottom / height,
                (effect?.ShadowDepth ?? 3) / height,
                (LrcTextBlock.Foreground as SolidColorBrush)?.Color ?? Colors.White,
                effect?.Color ?? Colors.Black,
                LrcTextBlock.FontWeight.ToOpenTypeWeight() >= FontWeights.SemiBold.ToOpenTypeWeight());
        }

        private TvOverlayItem? _overlayLyrics;
        private PitchGuideOverlay? _pitchGuideOverlay;
        private TvOverlayItem? _scoreSummaryOverlay;
        private TvOverlayItem? _loadingOverlay;
        private TvOverlayItem? _aiCornerStatusOverlay;
        private TvOverlayItem? _duetRoleBarOverlay;
        private System.Windows.Threading.DispatcherTimer? _scoreSummaryTimer;
        private System.Windows.Threading.DispatcherTimer? _duetRoleBarTimer;
        private System.Windows.Threading.DispatcherTimer? _aiCornerRetryTimer;
        private string? _pendingAiCornerStatusText;

        /// <summary>使用者在電視畫面點選合唱角色時觸發。</summary>
        public event Action<DuetRoleSelection>? DuetRoleSelected;

        /// <summary>電視畫面的疊加層 (跑馬燈/歌詞)，座標以 VideoContainer 為準。</summary>
        public ITvOverlay TvOverlay => _tvOverlay ??= MediaHostManager.Instance.Player.CreateTvOverlay(VideoContainer);

        /// <summary>Phase 3 捲動式音準導引帶疊加控制器。</summary>
        public PitchGuideOverlay PitchGuideOverlay => _pitchGuideOverlay ??= new PitchGuideOverlay(TvOverlay, PitchGuideRibbon);

        /// <summary>歌曲結束時於電視畫面顯示總分與 S/A/B/C 等級卡片（預設 5 秒自動隱藏）。</summary>
        public void ShowScoreSummary(double totalScore, UltimateKtv.Playback.PitchScoringMode mode, int durationMs = 5000)
        {
            if (ScoreSummaryBanner == null || ScoreSummaryValueText == null) return;

            HideScoreSummary();

            string modeLabel = mode == UltimateKtv.Playback.PitchScoringMode.Fun ? "歡唱模式" : "練歌模式";
            string grade = totalScore >= 90 ? "S" : (totalScore >= 80 ? "A" : (totalScore >= 70 ? "B" : "C"));
            if (ScoreSummaryTitleText != null) ScoreSummaryTitleText.Text = $"演唱結算  [{grade} 級]";
            ScoreSummaryValueText.Text = $"{Math.Round(totalScore):F0} 分 ({modeLabel})";

            if (TvOverlay.IsComposited)
            {
                ScoreSummaryBanner.Visibility = Visibility.Visible;
                ScoreSummaryBanner.UpdateLayout();
                _scoreSummaryOverlay = TvOverlay.ShowStatic(ScoreSummaryBanner, "pitch-score-summary");
            }
            else
            {
                ScoreSummaryBanner.Visibility = Visibility.Visible;
            }

            _scoreSummaryTimer ??= new System.Windows.Threading.DispatcherTimer();
            _scoreSummaryTimer.Stop();
            _scoreSummaryTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1000, durationMs));
            _scoreSummaryTimer.Tick -= ScoreSummaryTimer_Tick;
            _scoreSummaryTimer.Tick += ScoreSummaryTimer_Tick;
            _scoreSummaryTimer.Start();
        }

        /// <summary>在電視畫面中央顯示醒目的下載 / AI 處理載入圖示卡片，完成後呼叫 HideLoadingBanner 關閉。</summary>
        public void ShowLoadingBanner(string title, string statusMessage, double? progressPercent = null)
        {
            if (LoadingOverlayBanner == null || LoadingOverlayTitleText == null || LoadingOverlayStatusText == null) return;

            LoadingOverlayTitleText.Text = title;
            LoadingOverlayStatusText.Text = statusMessage ?? string.Empty;

            if (LoadingOverlayProgressBar != null)
            {
                if (progressPercent.HasValue)
                {
                    LoadingOverlayProgressBar.IsIndeterminate = false;
                    LoadingOverlayProgressBar.Value = Math.Clamp(progressPercent.Value, 0, 100);
                }
                else
                {
                    LoadingOverlayProgressBar.IsIndeterminate = true;
                }
            }

            LoadingOverlayBanner.Visibility = Visibility.Visible;
            LoadingOverlayBanner.UpdateLayout();

            if (TvOverlay.IsComposited)
            {
                if (_loadingOverlay != null)
                {
                    TvOverlay.Remove(_loadingOverlay);
                    _loadingOverlay = null;
                }

                var detached = BuildDetachedLoadingBanner(title, statusMessage ?? string.Empty, progressPercent);
                double width = LoadingOverlayBanner.ActualWidth;
                if (width < 1)
                {
                    detached.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    width = Math.Ceiling(detached.DesiredSize.Width);
                }
                if (width >= 1)
                {
                    _loadingOverlay = TvOverlay.ShowDetached(detached, width, LoadingOverlayBanner, new Vector(0, 0));
                }
            }
        }

        private Border BuildDetachedLoadingBanner(string title, string statusMessage, double? progressPercent)
        {
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = 760
            };

            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };

            header.Children.Add(new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3338BDF8")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF38BDF8")),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(26),
                Width = 52,
                Height = 52,
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "⏳",
                    FontSize = 26,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });

            header.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Microsoft JhengHei"),
                FontSize = 30,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });

            stack.Children.Add(header);

            stack.Children.Add(new TextBlock
            {
                Text = statusMessage,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFD0E6FF")),
                FontFamily = new FontFamily("Microsoft JhengHei"),
                FontSize = 21,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var progressBar = new ProgressBar
            {
                Width = 460,
                Height = 10,
                Minimum = 0,
                Maximum = 100,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF38BDF8")),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#33FFFFFF")),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                IsIndeterminate = !progressPercent.HasValue,
                Value = progressPercent.HasValue ? Math.Clamp(progressPercent.Value, 0, 100) : 0
            };
            stack.Children.Add(progressBar);

            return new Border
            {
                Background = LoadingOverlayBanner.Background,
                BorderBrush = LoadingOverlayBanner.BorderBrush,
                BorderThickness = LoadingOverlayBanner.BorderThickness,
                CornerRadius = LoadingOverlayBanner.CornerRadius,
                Padding = LoadingOverlayBanner.Padding,
                Child = stack
            };
        }

        public void HideLoadingBanner()
        {
            if (_loadingOverlay != null)
            {
                TvOverlay.Remove(_loadingOverlay);
                _loadingOverlay = null;
            }
            if (LoadingOverlayBanner != null)
            {
                LoadingOverlayBanner.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>在電視畫面中央顯示醒目的 AI 匯入處理中載入卡片，完成後呼叫 HideAiProcessingBanner 關閉。</summary>
        public void ShowAiProcessingBanner(string statusMessage)
        {
            ShowLoadingBanner("AI 匯入處理中...", statusMessage, null);
        }

        public void HideAiProcessingBanner() => HideLoadingBanner();

        /// <summary>於電視畫面左下角顯示精簡非侵入式 AI 處理狀態徽章（例如歌詞生成中）。</summary>
        public void ShowAiCornerStatus(string statusText)
        {
            if (AiCornerStatusBadge == null || AiCornerStatusText == null) return;

            string text = statusText ?? string.Empty;
            _pendingAiCornerStatusText = text;
            AiCornerStatusText.Text = text;
            AiCornerStatusBadge.Visibility = Visibility.Visible;
            AiCornerStatusBadge.UpdateLayout();

            if (TvOverlay.IsComposited)
            {
                RenderAiCornerStatusOverlay(text);
            }
        }

        private void RenderAiCornerStatusOverlay(string text)
        {
            if (AiCornerStatusBadge == null || AiCornerStatusText == null) return;
            if (AiCornerStatusBadge.Visibility != Visibility.Visible) return;

            if (_aiCornerStatusOverlay != null)
            {
                TvOverlay.Remove(_aiCornerStatusOverlay);
                _aiCornerStatusOverlay = null;
            }

            // Use ShowDetached so RenderTargetBitmap renders TextBlock glyphs directly
            // (VisualBrush in ShowStatic can produce blank text over native mpv HWND).
            var copyText = new TextBlock
            {
                Text = text,
                Foreground = AiCornerStatusText.Foreground,
                FontFamily = AiCornerStatusText.FontFamily,
                FontSize = AiCornerStatusText.FontSize,
                FontWeight = AiCornerStatusText.FontWeight
            };
            var detached = new Border
            {
                Background = AiCornerStatusBadge.Background,
                BorderBrush = AiCornerStatusBadge.BorderBrush,
                BorderThickness = AiCornerStatusBadge.BorderThickness,
                CornerRadius = AiCornerStatusBadge.CornerRadius,
                Padding = AiCornerStatusBadge.Padding,
                Child = copyText
            };

            double width = AiCornerStatusBadge.ActualWidth;
            if (width < 1)
            {
                detached.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                width = Math.Ceiling(detached.DesiredSize.Width);
            }

            if (width >= 1)
            {
                _aiCornerStatusOverlay = TvOverlay.ShowDetached(detached, width, AiCornerStatusBadge, new Vector(0, 0));
            }

            // If mpv OSD size isn't ready yet right at MediaOpened, retry shortly so the badge appears on top of video.
            if (_aiCornerStatusOverlay == null)
            {
                _aiCornerRetryTimer ??= new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(250)
                };
                _aiCornerRetryTimer.Tick -= AiCornerRetryTimer_Tick;
                _aiCornerRetryTimer.Tick += AiCornerRetryTimer_Tick;
                _aiCornerRetryTimer.Start();
            }
            else
            {
                _aiCornerRetryTimer?.Stop();
            }
        }

        private void AiCornerRetryTimer_Tick(object? sender, EventArgs e)
        {
            _aiCornerRetryTimer?.Stop();
            if (AiCornerStatusBadge?.Visibility == Visibility.Visible &&
                TvOverlay.IsComposited &&
                _aiCornerStatusOverlay == null &&
                !string.IsNullOrEmpty(_pendingAiCornerStatusText))
            {
                RenderAiCornerStatusOverlay(_pendingAiCornerStatusText);
            }
        }

        /// <summary>隱藏左下角 AI 狀態徽章。</summary>
        public void HideAiCornerStatus()
        {
            _aiCornerRetryTimer?.Stop();
            _pendingAiCornerStatusText = null;
            if (_aiCornerStatusOverlay != null)
            {
                TvOverlay.Remove(_aiCornerStatusOverlay);
                _aiCornerStatusOverlay = null;
            }
            if (AiCornerStatusBadge != null)
            {
                AiCornerStatusBadge.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>於電視畫面顯示合唱選角快捷列（預設 8 秒自動隱藏，預設全部伴唱）。</summary>
        public void ShowDuetRoleSelector(
            DuetRoleSelection currentSelection = DuetRoleSelection.AllAccompaniment,
            int autoDismissMs = 8000,
            string? roleALabel = null,
            string? roleBLabel = null)
        {
            if (DuetRoleBar == null) return;

            HideDuetRoleSelector();

            string labelA = string.IsNullOrWhiteSpace(roleALabel) ? "男聲" : roleALabel.Trim();
            string labelB = string.IsNullOrWhiteSpace(roleBLabel) ? "女聲" : roleBLabel.Trim();
            if (DuetBtnMale != null) DuetBtnMale.Content = $"我唱{labelA}";
            if (DuetBtnFemale != null) DuetBtnFemale.Content = $"我唱{labelB}";

            UpdateDuetRoleButtonStyles(currentSelection);

            DuetRoleBar.Visibility = Visibility.Visible;
            DuetRoleBar.UpdateLayout();

            if (TvOverlay.IsComposited)
            {
                _duetRoleBarOverlay = TvOverlay.ShowStatic(DuetRoleBar, "duet-role-bar");
            }

            _duetRoleBarTimer ??= new System.Windows.Threading.DispatcherTimer();
            _duetRoleBarTimer.Stop();
            _duetRoleBarTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1500, autoDismissMs));
            _duetRoleBarTimer.Tick -= DuetRoleBarTimer_Tick;
            _duetRoleBarTimer.Tick += DuetRoleBarTimer_Tick;
            _duetRoleBarTimer.Start();
        }

        /// <summary>隱藏合唱選角快捷列。</summary>
        public void HideDuetRoleSelector()
        {
            _duetRoleBarTimer?.Stop();
            if (_duetRoleBarOverlay != null)
            {
                TvOverlay.Remove(_duetRoleBarOverlay);
                _duetRoleBarOverlay = null;
            }
            if (DuetRoleBar != null)
            {
                DuetRoleBar.Visibility = Visibility.Collapsed;
            }
        }

        private void DuetRoleBarTimer_Tick(object? sender, EventArgs e)
        {
            HideDuetRoleSelector();
        }

        private void UpdateDuetRoleButtonStyles(DuetRoleSelection selected)
        {
            var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF0284C7"));
            var activeBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF38BDF8"));
            var inactiveBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#331E293B"));
            var inactiveBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6638BDF8"));

            void StyleBtn(Button? btn, bool isActive)
            {
                if (btn == null) return;
                btn.Background = isActive ? activeBg : inactiveBg;
                btn.BorderBrush = isActive ? activeBorder : inactiveBorder;
                btn.Foreground = isActive ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE0F2FE"));
            }

            StyleBtn(DuetBtnAll, selected == DuetRoleSelection.AllAccompaniment);
            StyleBtn(DuetBtnMale, selected == DuetRoleSelection.SingMale);
            StyleBtn(DuetBtnFemale, selected == DuetRoleSelection.SingFemale);
        }

        private void DuetBtnAll_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            UpdateDuetRoleButtonStyles(DuetRoleSelection.AllAccompaniment);
            DuetRoleSelected?.Invoke(DuetRoleSelection.AllAccompaniment);
            HideDuetRoleSelector();
        }

        private void DuetBtnMale_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            UpdateDuetRoleButtonStyles(DuetRoleSelection.SingMale);
            DuetRoleSelected?.Invoke(DuetRoleSelection.SingMale);
            HideDuetRoleSelector();
        }

        private void DuetBtnFemale_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            UpdateDuetRoleButtonStyles(DuetRoleSelection.SingFemale);
            DuetRoleSelected?.Invoke(DuetRoleSelection.SingFemale);
            HideDuetRoleSelector();
        }

        public void HideScoreSummary()
        {
            _scoreSummaryTimer?.Stop();
            if (_scoreSummaryOverlay != null)
            {
                TvOverlay.Remove(_scoreSummaryOverlay);
                _scoreSummaryOverlay = null;
            }
            if (ScoreSummaryBanner != null)
            {
                ScoreSummaryBanner.Visibility = Visibility.Collapsed;
            }
        }

        private void ScoreSummaryTimer_Tick(object? sender, EventArgs e)
        {
            HideScoreSummary();
        }

        /// <summary>
        /// libmpv：歌詞在原生影片視窗底下看不到，改把 LrcTextBlock (含陰影) 交給電視疊加層合成。
        /// </summary>
        private void UpdateOsdLyrics()
        {
            if (!TvOverlay.IsComposited) return;

            TvOverlay.Remove(_overlayLyrics);
            _overlayLyrics = null;
            if (LrcTextBlock.Visibility != Visibility.Visible || string.IsNullOrEmpty(LrcTextBlock.Text)) return;

            // 位置沿用 LrcTextBlock 在電視視窗的版面；用同樣屬性的複本 (外加留白容納陰影) 畫成點陣圖
            const double pad = 16;
            LrcTextBlock.UpdateLayout();
            var copy = new TextBlock
            {
                Text = LrcTextBlock.Text,
                Foreground = LrcTextBlock.Foreground,
                FontFamily = LrcTextBlock.FontFamily,
                FontSize = LrcTextBlock.FontSize,
                FontWeight = LrcTextBlock.FontWeight,
                TextWrapping = LrcTextBlock.TextWrapping,
                TextAlignment = LrcTextBlock.TextAlignment,
                Effect = LrcTextBlock.Effect?.CloneCurrentValue(),
                Width = LrcTextBlock.ActualWidth
            };
            var host = new Border { Padding = new Thickness(pad), Child = copy };
            _overlayLyrics = TvOverlay.ShowDetached(host, LrcTextBlock.ActualWidth + pad * 2, LrcTextBlock, new Vector(-pad, -pad));
        }

        /// <summary>
        /// Moves the window to the specified monitor and makes it fullscreen
        /// </summary>
        public void MoveToTargetMonitor()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("=== MoveToTargetMonitor Started ===");
                System.Diagnostics.Debug.WriteLine($"Target Monitor Index: {TargetMonitorIndex}");
                
                var monitors = GetMonitors();
                System.Diagnostics.Debug.WriteLine($"Available monitors: {monitors.Count}");
                
                // If no monitors detected, hide the window
                if (monitors.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine("No monitors detected. Hiding video display.");
                    this.Hide();
                    return;
                }

                MONITORINFO targetMonitor;
                
                // Ensure we're targeting a valid monitor
                if (TargetMonitorIndex >= 0 && TargetMonitorIndex < monitors.Count)
                {
                    targetMonitor = monitors[TargetMonitorIndex];
                    System.Diagnostics.Debug.WriteLine($"Using specified monitor {TargetMonitorIndex}");
                }
                else
                {
                    // Auto-correct invalid monitor index
                    System.Diagnostics.Debug.WriteLine($"Invalid monitor index {TargetMonitorIndex}. Available monitors: 0-{monitors.Count - 1}");
                    
                    // Default to the opposite monitor from what would be typical
                    // If we have 2 monitors, use monitor 1 (secondary) as default
                    if (monitors.Count > 1)
                    {
                        TargetMonitorIndex = monitors.Count > 2 ? 1 : (monitors.Count - 1);
                        targetMonitor = monitors[TargetMonitorIndex];
                        System.Diagnostics.Debug.WriteLine($"Auto-corrected to monitor {TargetMonitorIndex}");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("No secondary monitor available, hiding video display.");
                        this.Hide();
                        return;
                    }
                }

                // Set window position and size to fill the entire monitor
                var monitorRect = targetMonitor.rcMonitor;
                System.Diagnostics.Debug.WriteLine($"Target monitor bounds (raw): Left={monitorRect.Left}, Top={monitorRect.Top}, Right={monitorRect.Right}, Bottom={monitorRect.Bottom}");
                
                // Get DPI scale factor for this monitor and convert to WPF DIUs
                double dpiScale = GetDpiScaleForMonitor(TargetMonitorIndex);
                System.Diagnostics.Debug.WriteLine($"DPI scale factor for monitor {TargetMonitorIndex}: {dpiScale}");
                
                double newLeft = monitorRect.Left / dpiScale;
                double newTop = monitorRect.Top / dpiScale;
                double newWidth = (monitorRect.Right - monitorRect.Left) / dpiScale;
                double newHeight = (monitorRect.Bottom - monitorRect.Top) / dpiScale;
                
                System.Diagnostics.Debug.WriteLine($"Setting window position (DPI adjusted): ({newLeft}, {newTop}) size: {newWidth}x{newHeight}");
                
                // Ensure window is in normal state before positioning
                this.WindowState = WindowState.Normal;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                
                // Set position and size to fill the entire monitor (using DPI-adjusted values)
                this.Left = newLeft;
                this.Top = newTop;
                this.Width = newWidth;
                this.Height = newHeight;
                
                // Don't set visibility here - let the caller control when to show the window
                System.Diagnostics.Debug.WriteLine($"Window positioned at ({this.Left}, {this.Top}) with size {this.Width}x{this.Height}");

                System.Diagnostics.Debug.WriteLine($"Video display positioned on monitor {TargetMonitorIndex} at ({this.Left}, {this.Top}) {this.Width}x{this.Height}");
                System.Diagnostics.Debug.WriteLine($"Window state: {this.WindowState}, Startup location: {this.WindowStartupLocation}");
                System.Diagnostics.Debug.WriteLine("=== MoveToTargetMonitor Completed ===");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"=== ERROR in MoveToTargetMonitor ===");
                System.Diagnostics.Debug.WriteLine($"Exception Type: {ex.GetType().Name}");
                System.Diagnostics.Debug.WriteLine($"Message: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"=== END ERROR ===");
                
                // On error, hide the window to prevent overlay
                this.Hide();
            }
        }

        /// <summary>
        /// Hosts the provided media player element in this window.
        /// Detaches the element from its previous parent first.
        /// </summary>
        /// <param name="element">The UIElement to host (e.g., a MediaUriElement).</param>
        public void SetMediaPlayer(UIElement element)
        {
            // If the element is already here, do nothing.
            if (VideoContainer.Children.Contains(element))
            {
                return;
            }

            // Detach from any previous parent.
            var parent = (element as FrameworkElement)?.Parent as Panel;
            parent?.Children.Remove(element);

            // Remove existing media player elements but keep overlay containers
            ClearMediaPlayer();

            // Add the new media player element at index 0 (the bottom of the Z-order)
            // so that overlay elements like MarqueeContainer and LrcTextBlock stay on top.
            VideoContainer.Children.Insert(0, element);
        }

        public void ClearMediaPlayer()
        {
            // Only clear media player elements, keep all overlay containers and banners
            var elementsToRemove = VideoContainer.Children.Cast<UIElement>()
                .Where(child => {
                    if (child is FrameworkElement fe && (
                        fe.Name == "MarqueeContainer" ||
                        fe.Name == "VideoContainer" ||
                        fe.Name == "LrcTextBlock" ||
                        fe.Name == "PitchGuideRibbon" ||
                        fe.Name == "ScoreSummaryBanner" ||
                        fe.Name == "LoadingOverlayBanner" ||
                        fe.Name == "AiCornerStatusBadge" ||
                        fe.Name == "DuetRoleBar"))
                    {
                        return false;
                    }
                    return true;
                })
                .ToList();

            foreach (var element in elementsToRemove)
            {
                VideoContainer.Children.Remove(element);
            }
        }

        /// <summary>
        /// Unhooks the custom closing event and forces the window to close.
        /// </summary>
        public void ForceClose()
        {
            this.Closing -= VideoDisplayWindow_Closing;
            this.Close();
        }
        
        /// <summary>
        /// Sets the window to responsive fullscreen mode
        /// </summary>
        private void SetResponsiveFullscreen()
        {
            try
            {
                // Get primary screen dimensions using WPF SystemParameters
                var screenWidth = SystemParameters.PrimaryScreenWidth;
                var screenHeight = SystemParameters.PrimaryScreenHeight;
                
                this.Left = 0;
                this.Top = 0;
                this.Width = screenWidth;
                this.Height = screenHeight;
                this.WindowState = WindowState.Maximized;
                
                System.Diagnostics.Debug.WriteLine($"Set responsive fullscreen: {screenWidth}x{screenHeight}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error setting responsive fullscreen: {ex.Message}");
            }
        }

        /// <summary>
        /// Gets available monitor information for display settings
        /// </summary>
        public static string[] GetAvailableMonitors()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("=== GetAvailableMonitors Started ===");
                var monitors = GetMonitors();
                System.Diagnostics.Debug.WriteLine($"GetMonitors returned {monitors.Count} monitors");
                
                var monitorInfo = new string[monitors.Count];
                
                for (int i = 0; i < monitors.Count; i++)
                {
                    var monitor = monitors[i];
                    var width = monitor.rcMonitor.Right - monitor.rcMonitor.Left;
                    var height = monitor.rcMonitor.Bottom - monitor.rcMonitor.Top;
                    var isPrimary = (monitor.dwFlags & 1) != 0 ? " (Primary)" : "";
                    monitorInfo[i] = $"Monitor {i + 1}: {width}x{height}{isPrimary}";
                    System.Diagnostics.Debug.WriteLine($"Monitor {i}: {monitorInfo[i]} - Bounds: ({monitor.rcMonitor.Left}, {monitor.rcMonitor.Top}, {monitor.rcMonitor.Right}, {monitor.rcMonitor.Bottom})");
                }
                
                System.Diagnostics.Debug.WriteLine("=== GetAvailableMonitors Completed ===");
                return monitorInfo;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"=== ERROR in GetAvailableMonitors ===");
                System.Diagnostics.Debug.WriteLine($"Exception: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"=== END ERROR ===");
                return new string[] { "Monitor 1: Error detecting monitors" };
            }
        }

        /// <summary>
        /// Gets a list of all monitor information structures.
        /// </summary>
        /// <returns>A list of MONITORINFO for all detected displays.</returns>
        public static System.Collections.Generic.List<MONITORINFO> GetAvailableMonitorsInfo()
        {
            return GetMonitors();
        }

        /// <summary>
        /// Gets the DPI scale factor for a specific monitor.
        /// Returns the scale factor (e.g., 1.0 for 100%, 1.5 for 150%, 2.0 for 200%).
        /// </summary>
        /// <param name="monitorIndex">The 0-based index of the monitor.</param>
        /// <returns>The DPI scale factor.</returns>
        public static double GetDpiScaleForMonitor(int monitorIndex)
        {
            try
            {
                // Try to get per-monitor DPI if we have the handle
                if (_monitorHandles.TryGetValue(monitorIndex, out IntPtr hMonitor))
                {
                    // MDT_EFFECTIVE_DPI = 0 (get the effective DPI used for scaling)
                    int result = GetDpiForMonitor(hMonitor, 0, out uint dpiX, out uint dpiY);
                    if (result == 0) // S_OK
                    {
                        double scale = dpiX / 96.0; // 96 is the standard DPI (100%)
                        System.Diagnostics.Debug.WriteLine($"GetDpiScaleForMonitor({monitorIndex}): DPI={dpiX}, Scale={scale}");
                        return scale;
                    }
                    System.Diagnostics.Debug.WriteLine($"GetDpiForMonitor failed with result: {result}");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"No monitor handle found for index {monitorIndex}");
                }

                // Fallback: get system DPI
                uint systemDpi = GetDpiForSystem();
                double fallbackScale = systemDpi / 96.0;
                System.Diagnostics.Debug.WriteLine($"Using system DPI fallback: DPI={systemDpi}, Scale={fallbackScale}");
                return fallbackScale;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error getting DPI scale: {ex.Message}. Defaulting to 1.0");
                return 1.0; // Default to no scaling on error
            }
        }

        private static System.Collections.Generic.List<MONITORINFO> GetMonitors()
        {
            try
            {
                // Return cached list if already initialized
                if (_monitorsInitialized && _monitors.Count > 0)
                {
                    System.Diagnostics.Debug.WriteLine($"=== GetMonitors: Using cached list ({_monitors.Count} monitors) ===");
                    return _monitors;
                }
                
                System.Diagnostics.Debug.WriteLine("=== GetMonitors Started ===");
                _monitors.Clear();
                _monitorHandles.Clear();
                System.Diagnostics.Debug.WriteLine("Calling EnumDisplayMonitors...");
                bool result = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, MonitorEnumProc, IntPtr.Zero);
                System.Diagnostics.Debug.WriteLine($"EnumDisplayMonitors result: {result}");
                System.Diagnostics.Debug.WriteLine($"Found {_monitors.Count} monitors");
                _monitorsInitialized = true; // Mark as initialized
                System.Diagnostics.Debug.WriteLine("=== GetMonitors Completed ===");
                return _monitors;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"=== ERROR in GetMonitors ===");
                System.Diagnostics.Debug.WriteLine($"Exception: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"=== END ERROR ===");
                return new System.Collections.Generic.List<MONITORINFO>();
            }
        }

        private static bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"MonitorEnumProc called - hMonitor: {hMonitor}");
                var mi = new MONITORINFO();
                mi.cbSize = (uint)Marshal.SizeOf(mi);
                
                bool result = GetMonitorInfo(hMonitor, ref mi);
                System.Diagnostics.Debug.WriteLine($"GetMonitorInfo result: {result}");
                
                if (result)
                {
                    int monitorIndex = _monitors.Count;
                    _monitors.Add(mi);
                    _monitorHandles[monitorIndex] = hMonitor; // Store handle for DPI lookup
                    System.Diagnostics.Debug.WriteLine($"Added monitor {_monitors.Count}: Bounds=({mi.rcMonitor.Left},{mi.rcMonitor.Top},{mi.rcMonitor.Right},{mi.rcMonitor.Bottom}), Primary={(mi.dwFlags & 1) != 0}");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("GetMonitorInfo failed");
                }
                
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ERROR in MonitorEnumProc: {ex.Message}");
                return false;
            }
        }
    }
}
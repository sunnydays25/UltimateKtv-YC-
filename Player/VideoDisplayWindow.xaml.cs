using System;
using System.Collections.Generic;
using System.Globalization;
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
        private TvOverlayItem? _subtitleDelayToastOverlay;
        private System.Windows.Threading.DispatcherTimer? _scoreSummaryTimer;
        private System.Windows.Threading.DispatcherTimer? _duetRoleBarTimer;
        private System.Windows.Threading.DispatcherTimer? _subtitleDelayToastTimer;
        private System.Windows.Threading.DispatcherTimer? _aiCornerRetryTimer;
        private string? _pendingAiCornerStatusText;

        /// <summary>使用者在電視畫面點選合唱角色時觸發。</summary>
        public event Action<DuetRoleSelection>? DuetRoleSelected;

        /// <summary>電視畫面的疊加層 (跑馬燈/歌詞)，座標以 VideoContainer 為準。</summary>
        public ITvOverlay TvOverlay => _tvOverlay ??= MediaHostManager.Instance.Player.CreateTvOverlay(VideoContainer);

        /// <summary>Phase 3 捲動式音準導引帶疊加控制器。</summary>
        public PitchGuideOverlay PitchGuideOverlay => _pitchGuideOverlay ??= new PitchGuideOverlay(TvOverlay, PitchGuideRibbon);

        /// <summary>歌曲結束時於電視畫面顯示 3D 霓虹總分結算卡片（預設 6 秒自動隱藏）。</summary>
        public void ShowScoreSummary(
            double totalScore,
            UltimateKtv.Playback.PitchScoringMode mode,
            int durationMs = 6000,
            double pitchAcc = 0,
            double coverage = 0,
            int maxCombo = 0,
            IReadOnlyList<UltimateKtv.Playback.PhraseScore>? phrases = null)
        {
            if (ScoreSummaryBanner == null || ScoreSummaryValueText == null) return;

            HideScoreSummary();

            string modeLabel = mode == UltimateKtv.Playback.PitchScoringMode.Fun ? "歡唱模式" : "練歌模式";
            string grade;
            string header;
            if (totalScore >= 96.0) { grade = "SSS"; header = "👑 殿堂級歌神降臨！"; }
            else if (totalScore >= 92.0) { grade = "SS"; header = "🔥 完美演出・震撼全場！"; }
            else if (totalScore >= 86.0) { grade = "S"; header = "🔥 實力爆棚・全場沸騰！"; }
            else if (totalScore >= 78.0) { grade = "A"; header = "✨ 實力派好聲音！"; }
            else if (totalScore >= 68.0) { grade = "B"; header = "🎵 漸入佳境・越來越好！"; }
            else { grade = "C"; header = "🎵 熱情開唱・越唱越棒！"; }

            if (ScoreSummaryTitleText != null) ScoreSummaryTitleText.Text = $"{header}  [{grade} 級]";
            ScoreSummaryValueText.Text = $"{Math.Round(totalScore):F0} 分 ({modeLabel})";

            if (TvOverlay.IsComposited)
            {
                ScoreSummaryBanner.Visibility = Visibility.Collapsed;
                if (ScoreSummaryHeatmapHost != null)
                {
                    ScoreSummaryHeatmapHost.Children.Clear();
                    ScoreSummaryHeatmapHost.Visibility = Visibility.Collapsed;
                }
                var detached = BuildDetachedScoreSummaryCard(totalScore, modeLabel, grade, header, pitchAcc, coverage, maxCombo, phrases);
                const double cardW = 680.0;
                detached.Measure(new Size(cardW, double.PositiveInfinity));
                double cardH = Math.Ceiling(detached.DesiredSize.Height);

                VideoContainer.UpdateLayout();
                double containerW = VideoContainer.ActualWidth > 1 ? VideoContainer.ActualWidth : (ActualWidth > 1 ? ActualWidth : SystemParameters.PrimaryScreenWidth);
                double containerH = VideoContainer.ActualHeight > 1 ? VideoContainer.ActualHeight : (ActualHeight > 1 ? ActualHeight : SystemParameters.PrimaryScreenHeight);
                var offset = new Vector((containerW - cardW) * 0.5, (containerH - cardH) * 0.5);

                _scoreSummaryOverlay = TvOverlay.ShowDetached(detached, cardW, VideoContainer, offset, "pitch-score-summary");
            }
            else
            {
                if (ScoreSummaryHeatmapHost != null)
                {
                    ScoreSummaryHeatmapHost.Children.Clear();
                    var heatmap = BuildPhraseHeatmapSection(phrases);
                    if (heatmap != null)
                    {
                        ScoreSummaryHeatmapHost.Children.Add(heatmap);
                        ScoreSummaryHeatmapHost.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        ScoreSummaryHeatmapHost.Visibility = Visibility.Collapsed;
                    }
                }
                ScoreSummaryBanner.Visibility = Visibility.Visible;
            }

            _scoreSummaryTimer ??= new System.Windows.Threading.DispatcherTimer();
            _scoreSummaryTimer.Stop();
            _scoreSummaryTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1000, durationMs));
            _scoreSummaryTimer.Tick -= ScoreSummaryTimer_Tick;
            _scoreSummaryTimer.Tick += ScoreSummaryTimer_Tick;
            _scoreSummaryTimer.Start();
        }

        private sealed class ScoreVectorBadgeElement : FrameworkElement
        {
            private readonly string _text;
            private readonly double _fontSize;
            private readonly Color _topColor;
            private readonly Color _midColor;
            private readonly Color _botColor;
            private readonly Color _glowColor;

            public ScoreVectorBadgeElement(
                string text,
                double fontSize,
                Color topColor,
                Color midColor,
                Color botColor,
                Color glowColor)
            {
                _text = text;
                _fontSize = fontSize;
                _topColor = topColor;
                _midColor = midColor;
                _botColor = botColor;
                _glowColor = glowColor;
            }

            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth > 0 ? ActualWidth : Width;
                double h = ActualHeight > 0 ? ActualHeight : Height;
                if (double.IsNaN(w) || double.IsNaN(h) || w < 10 || h < 10) return;

                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var tf = new Typeface(new FontFamily("Segoe UI Black, Microsoft JhengHei"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
                var ft = new FormattedText(_text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    tf, _fontSize, Brushes.White, dpi);
                var geo = ft.BuildGeometry(new Point(0, 0));
                var b = geo.Bounds;

                dc.PushTransform(new TranslateTransform(w * 0.5 - (b.X + b.Width * 0.5), h * 0.5 - (b.Y + b.Height * 0.5)));

                // 3D extrusion
                dc.PushTransform(new TranslateTransform(4.0, 5.0));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(228, 6, 4, 16)),
                    new Pen(new SolidColorBrush(Color.FromArgb(228, 6, 4, 16)), 5.0) { LineJoin = PenLineJoin.Round }, geo);
                dc.Pop();

                // Neon outer glow
                dc.DrawGeometry(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(145, _glowColor.R, _glowColor.G, _glowColor.B)), 12.0) { LineJoin = PenLineJoin.Round }, geo);

                // Arcade outline
                dc.DrawGeometry(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(255, 16, 10, 28)), 4.5) { LineJoin = PenLineJoin.Round }, geo);

                // 3-stop metallic gradient fill
                var fill = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(_topColor, 0.0),
                        new GradientStop(_midColor, 0.50),
                        new GradientStop(_botColor, 1.0)
                    }
                };
                dc.DrawGeometry(fill, null, geo);

                dc.Pop();
            }
        }

        private Border BuildDetachedScoreSummaryCard(
            double totalScore,
            string modeLabel,
            string grade,
            string header,
            double pitchAcc,
            double coverage,
            int maxCombo,
            IReadOnlyList<UltimateKtv.Playback.PhraseScore>? phrases)
        {
            Color rimCol, glowCol, topCol, midCol, botCol;
            if (totalScore >= 92.0)
            {
                rimCol = Color.FromArgb(255, 255, 215, 64);
                glowCol = Color.FromArgb(255, 255, 152, 0);
                topCol = Color.FromArgb(255, 255, 253, 230);
                midCol = Color.FromArgb(255, 255, 215, 64);
                botCol = Color.FromArgb(255, 245, 124, 0);
            }
            else if (totalScore >= 86.0)
            {
                rimCol = Color.FromArgb(255, 251, 191, 36);
                glowCol = Color.FromArgb(255, 245, 158, 11);
                topCol = Color.FromArgb(255, 255, 251, 235);
                midCol = Color.FromArgb(255, 251, 191, 36);
                botCol = Color.FromArgb(255, 217, 119, 6);
            }
            else if (totalScore >= 78.0)
            {
                rimCol = Color.FromArgb(255, 56, 189, 248);
                glowCol = Color.FromArgb(255, 14, 165, 233);
                topCol = Color.FromArgb(255, 240, 249, 255);
                midCol = Color.FromArgb(255, 56, 189, 248);
                botCol = Color.FromArgb(255, 2, 132, 199);
            }
            else
            {
                rimCol = Color.FromArgb(255, 148, 163, 184);
                glowCol = Color.FromArgb(255, 56, 189, 248);
                topCol = Color.FromArgb(255, 248, 250, 252);
                midCol = Color.FromArgb(255, 186, 230, 253);
                botCol = Color.FromArgb(255, 100, 116, 139);
            }

            var rootStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };

            // Top row: Header + Mode badge
            var topRow = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var headerText = new TextBlock
            {
                Text = header,
                Foreground = new SolidColorBrush(rimCol),
                FontFamily = new FontFamily("Microsoft JhengHei"),
                FontSize = 26,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(headerText, 0);
            topRow.Children.Add(headerText);

            var modePill = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(80, glowCol.R, glowCol.G, glowCol.B)),
                BorderBrush = new SolidColorBrush(rimCol),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 5, 14, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = modeLabel,
                    Foreground = Brushes.White,
                    FontFamily = new FontFamily("Microsoft JhengHei"),
                    FontSize = 17,
                    FontWeight = FontWeights.Bold
                }
            };
            Grid.SetColumn(modePill, 1);
            topRow.Children.Add(modePill);
            rootStack.Children.Add(topRow);

            // Middle hero row: Giant 3D Grade Badge (left) + Hero Final Score (right)
            var heroGrid = new Grid { Margin = new Thickness(0, 0, 0, 22) };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var gradeContainer = new Border
            {
                Height = 140,
                Background = new RadialGradientBrush(
                    Color.FromArgb(75, glowCol.R, glowCol.G, glowCol.B),
                    Color.FromArgb(0, glowCol.R, glowCol.G, glowCol.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(145, rimCol.R, rimCol.G, rimCol.B)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(20),
                Child = new ScoreVectorBadgeElement(grade, grade.Length >= 3 ? 82.0 : 94.0, topCol, midCol, botCol, glowCol)
                {
                    Width = 240,
                    Height = 132
                }
            };
            Grid.SetColumn(gradeContainer, 0);
            heroGrid.Children.Add(gradeContainer);

            var scoreStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            scoreStack.Children.Add(new ScoreVectorBadgeElement($"{Math.Round(totalScore):F0}", 104.0, topCol, midCol, botCol, glowCol)
            {
                Width = 210,
                Height = 130
            });
            scoreStack.Children.Add(new TextBlock
            {
                Text = "分",
                Foreground = new SolidColorBrush(Color.FromArgb(240, 241, 245, 249)),
                FontFamily = new FontFamily("Microsoft JhengHei"),
                FontSize = 36,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 20)
            });
            Grid.SetColumn(scoreStack, 1);
            heroGrid.Children.Add(scoreStack);

            rootStack.Children.Add(heroGrid);

            // Bottom row: 3 glass stat pills
            var statsGrid = new Grid();
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border MakeStatPill(string label, string value, Color accent)
            {
                return new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(145, 20, 29, 52)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(150, accent.R, accent.G, accent.B)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(12, 10, 12, 10),
                    Child = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = label,
                                Foreground = new SolidColorBrush(Color.FromArgb(215, 203, 213, 225)),
                                FontFamily = new FontFamily("Microsoft JhengHei"),
                                FontSize = 15,
                                FontWeight = FontWeights.SemiBold,
                                HorizontalAlignment = HorizontalAlignment.Center
                            },
                            new TextBlock
                            {
                                Text = value,
                                Foreground = Brushes.White,
                                FontFamily = new FontFamily("Microsoft JhengHei"),
                                FontSize = 23,
                                FontWeight = FontWeights.Bold,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                Margin = new Thickness(0, 2, 0, 0)
                            }
                        }
                    }
                };
            }

            var p1 = MakeStatPill("🎯 音準", $"{pitchAcc:F0}%", Color.FromArgb(255, 56, 189, 248));
            Grid.SetColumn(p1, 0);
            statsGrid.Children.Add(p1);

            var p2 = MakeStatPill("📊 完成度", $"{coverage:F0}%", Color.FromArgb(255, 74, 222, 128));
            Grid.SetColumn(p2, 2);
            statsGrid.Children.Add(p2);

            var p3 = MakeStatPill("🔥 最高", $"{maxCombo} COMBO", Color.FromArgb(255, 251, 146, 60));
            Grid.SetColumn(p3, 4);
            statsGrid.Children.Add(p3);

            rootStack.Children.Add(statsGrid);

            var heatmapSection = BuildPhraseHeatmapSection(phrases);
            if (heatmapSection != null)
            {
                heatmapSection.Margin = new Thickness(0, 18, 0, 0);
                rootStack.Children.Add(heatmapSection);
            }

            var cardBg = new LinearGradientBrush(
                Color.FromArgb(242, 10, 14, 28),
                Color.FromArgb(232, 18, 24, 46),
                90.0);

            return new Border
            {
                Width = 680,
                Background = cardBg,
                BorderBrush = new SolidColorBrush(rimCol),
                BorderThickness = new Thickness(3),
                CornerRadius = new CornerRadius(24),
                Padding = new Thickness(32, 26, 32, 26),
                Child = rootStack
            };
        }

        private static FrameworkElement? BuildPhraseHeatmapSection(IReadOnlyList<UltimateKtv.Playback.PhraseScore>? phrases)
        {
            if (phrases == null || phrases.Count == 0) return null;

            const int maxBars = 36;
            List<UltimateKtv.Playback.PhraseScore> displayPhrases;
            if (phrases.Count <= maxBars)
            {
                displayPhrases = phrases.ToList();
            }
            else
            {
                displayPhrases = new List<UltimateKtv.Playback.PhraseScore>(maxBars);
                for (int i = 0; i < maxBars; i++)
                {
                    int srcIdx = (int)Math.Floor(i * (double)phrases.Count / maxBars);
                    displayPhrases.Add(phrases[Math.Clamp(srcIdx, 0, phrases.Count - 1)]);
                }
            }

            var weakest = phrases
                .Where(p => p.ScoredFrames > 0)
                .OrderBy(p => p.Score)
                .FirstOrDefault();

            var container = new StackPanel();

            // Header + color legend
            var headerRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var sectionTitle = new TextBlock
            {
                Text = "📈 逐句表現熱力圖",
                Foreground = new SolidColorBrush(Color.FromArgb(230, 226, 232, 240)),
                FontFamily = new FontFamily("Microsoft JhengHei"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sectionTitle, 0);
            headerRow.Children.Add(sectionTitle);

            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            void AddLegendItem(Color c, string text)
            {
                legend.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(c),
                    Margin = new Thickness(8, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                legend.Children.Add(new TextBlock
                {
                    Text = text,
                    Foreground = new SolidColorBrush(Color.FromArgb(190, 203, 213, 225)),
                    FontFamily = new FontFamily("Microsoft JhengHei"),
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            AddLegendItem(Color.FromArgb(255, 255, 215, 64), "90+");
            AddLegendItem(Color.FromArgb(255, 52, 211, 153), "80+");
            AddLegendItem(Color.FromArgb(255, 251, 191, 36), "68+");
            AddLegendItem(Color.FromArgb(255, 251, 113, 133), "<68");
            Grid.SetColumn(legend, 1);
            headerRow.Children.Add(legend);
            container.Children.Add(headerRow);

            // Heatmap pill bars grid
            bool showLabels = phrases.Count <= 16;
            var barGrid = new Grid();
            barGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
            if (showLabels)
                barGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < displayPhrases.Count; i++)
            {
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var p = displayPhrases[i];
                Color fillColor;
                if (p.ScoredFrames <= 0)
                    fillColor = Color.FromArgb(140, 51, 65, 85);
                else if (p.Score >= 90.0)
                    fillColor = Color.FromArgb(255, 255, 215, 64);
                else if (p.Score >= 80.0)
                    fillColor = Color.FromArgb(255, 52, 211, 153);
                else if (p.Score >= 68.0)
                    fillColor = Color.FromArgb(255, 251, 191, 36);
                else
                    fillColor = Color.FromArgb(255, 251, 113, 133);

                bool isWeakest = weakest != null && p.PhraseIndex == weakest.PhraseIndex;
                var pill = new Border
                {
                    Height = 16,
                    Margin = new Thickness(1.5, 0, 1.5, 0),
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(fillColor),
                    BorderBrush = isWeakest ? Brushes.White : null,
                    BorderThickness = isWeakest ? new Thickness(1.5) : new Thickness(0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetRow(pill, 0);
                Grid.SetColumn(pill, i);
                barGrid.Children.Add(pill);

                if (showLabels)
                {
                    var idxText = new TextBlock
                    {
                        Text = (p.PhraseIndex + 1).ToString(CultureInfo.InvariantCulture),
                        Foreground = new SolidColorBrush(isWeakest
                            ? Color.FromArgb(255, 255, 255, 255)
                            : Color.FromArgb(165, 148, 163, 184)),
                        FontFamily = new FontFamily("Segoe UI"),
                        FontSize = 11,
                        FontWeight = isWeakest ? FontWeights.Bold : FontWeights.Normal,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 3, 0, 0)
                    };
                    Grid.SetRow(idxText, 1);
                    Grid.SetColumn(idxText, i);
                    barGrid.Children.Add(idxText);
                }
            }

            var barHost = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(120, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(75, 148, 163, 184)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 7, 8, showLabels ? 5 : 7),
                Child = barGrid
            };
            container.Children.Add(barHost);

            // Coaching note pill for weakest scored phrase
            if (weakest != null)
            {
                var ts = TimeSpan.FromMilliseconds(Math.Max(0.0, weakest.StartMs));
                string timeText = $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
                int phraseNum = weakest.PhraseIndex + 1;
                string noteText = $"💡 最需加強：第 {phraseNum} 句（{timeText}）約 {Math.Round(weakest.Score):F0} 分，建議稍放慢或微調 Key 再練一次！";

                var noteBorderColor = weakest.Score < 68.0
                    ? Color.FromArgb(140, 251, 113, 133)
                    : Color.FromArgb(140, 251, 191, 36);

                container.Children.Add(new Border
                {
                    Margin = new Thickness(0, 10, 0, 0),
                    Background = new SolidColorBrush(Color.FromArgb(135, 30, 41, 59)),
                    BorderBrush = new SolidColorBrush(noteBorderColor),
                    BorderThickness = new Thickness(1.2),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 7, 14, 7),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = noteText,
                        Foreground = new SolidColorBrush(Color.FromArgb(245, 241, 245, 249)),
                        FontFamily = new FontFamily("Microsoft JhengHei"),
                        FontSize = 14,
                        FontWeight = FontWeights.SemiBold,
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap
                    }
                });
            }

            return container;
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

            if (TvOverlay.IsComposited)
            {
                DuetRoleBar.Visibility = Visibility.Collapsed;
                var detached = BuildDetachedDuetRoleBar(currentSelection, labelA, labelB);
                detached.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double cardW = Math.Ceiling(detached.DesiredSize.Width);
                double cardH = Math.Ceiling(detached.DesiredSize.Height);

                VideoContainer.UpdateLayout();
                double containerW = VideoContainer.ActualWidth > 1 ? VideoContainer.ActualWidth : (ActualWidth > 1 ? ActualWidth : SystemParameters.PrimaryScreenWidth);
                double containerH = VideoContainer.ActualHeight > 1 ? VideoContainer.ActualHeight : (ActualHeight > 1 ? ActualHeight : SystemParameters.PrimaryScreenHeight);
                double bottomMargin = DuetRoleBar.Margin.Bottom > 0 ? DuetRoleBar.Margin.Bottom : 170.0;
                var offset = new Vector((containerW - cardW) * 0.5, containerH - cardH - bottomMargin);

                _duetRoleBarOverlay = TvOverlay.ShowDetached(detached, cardW, VideoContainer, offset, "duet-role-bar");
            }
            else
            {
                DuetRoleBar.Visibility = Visibility.Visible;
                DuetRoleBar.UpdateLayout();
            }

            _duetRoleBarTimer ??= new System.Windows.Threading.DispatcherTimer();
            _duetRoleBarTimer.Stop();
            _duetRoleBarTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1500, autoDismissMs));
            _duetRoleBarTimer.Tick -= DuetRoleBarTimer_Tick;
            _duetRoleBarTimer.Tick += DuetRoleBarTimer_Tick;
            _duetRoleBarTimer.Start();
        }

        private Border BuildDetachedDuetRoleBar(DuetRoleSelection selected, string labelA, string labelB)
        {
            var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF0284C7"));
            var activeBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF38BDF8"));
            var inactiveBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#331E293B"));
            var inactiveBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6638BDF8"));
            var inactiveFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE0F2FE"));

            Border MakePill(string text, bool active, bool addRightMargin) => new()
            {
                Background = active ? activeBg : inactiveBg,
                BorderBrush = active ? activeBorder : inactiveBorder,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 8, 16, 8),
                Margin = addRightMargin ? new Thickness(0, 0, 8, 0) : new Thickness(0),
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = new FontFamily("Microsoft JhengHei"),
                    FontSize = 18,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = active ? Brushes.White : inactiveFg
                }
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock
            {
                Text = "🎤 合唱選角：",
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Microsoft JhengHei"),
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
            row.Children.Add(MakePill("全部伴唱", selected == DuetRoleSelection.AllAccompaniment, true));
            row.Children.Add(MakePill($"我唱{labelA}", selected == DuetRoleSelection.SingMale, true));
            row.Children.Add(MakePill($"我唱{labelB}", selected == DuetRoleSelection.SingFemale, false));

            return new Border
            {
                Background = DuetRoleBar.Background,
                BorderBrush = DuetRoleBar.BorderBrush,
                BorderThickness = DuetRoleBar.BorderThickness,
                CornerRadius = DuetRoleBar.CornerRadius,
                Padding = DuetRoleBar.Padding,
                Child = row
            };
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

        /// <summary>於電視畫面顯示歌詞時間偏移微調提示（2 秒自動隱藏）。</summary>
        public void ShowSubtitleDelayToast(double delaySeconds)
        {
            double rounded = Math.Round(delaySeconds, 2);
            string text = Math.Abs(rounded) < 0.005
                ? "⏱ 歌詞偏移：已歸零"
                : $"⏱ 歌詞偏移：{(rounded > 0 ? "+" : "")}{rounded.ToString("0.##", CultureInfo.InvariantCulture)} 秒";

            if (SubtitleDelayToastText != null)
                SubtitleDelayToastText.Text = text;

            if (TvOverlay.IsComposited)
            {
                if (SubtitleDelayToastBorder != null)
                    SubtitleDelayToastBorder.Visibility = Visibility.Collapsed;

                var detached = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(224, 16, 22, 38)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(18),
                    Padding = new Thickness(20, 9, 20, 9),
                    Child = new TextBlock
                    {
                        Text = text,
                        Foreground = new SolidColorBrush(Color.FromArgb(255, 240, 249, 255)),
                        FontFamily = new FontFamily("Microsoft JhengHei"),
                        FontSize = 20,
                        FontWeight = FontWeights.Bold
                    }
                };
                detached.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double toastW = Math.Ceiling(detached.DesiredSize.Width);
                double toastH = Math.Ceiling(detached.DesiredSize.Height);

                VideoContainer.UpdateLayout();
                double containerW = VideoContainer.ActualWidth > 1 ? VideoContainer.ActualWidth : (ActualWidth > 1 ? ActualWidth : SystemParameters.PrimaryScreenWidth);
                double containerH = VideoContainer.ActualHeight > 1 ? VideoContainer.ActualHeight : (ActualHeight > 1 ? ActualHeight : SystemParameters.PrimaryScreenHeight);
                var offset = new Vector((containerW - toastW) * 0.5, containerH - toastH - 185.0);

                _subtitleDelayToastOverlay = TvOverlay.ShowDetached(detached, toastW, VideoContainer, offset, "sub-delay-toast");
            }
            else if (SubtitleDelayToastBorder != null)
            {
                SubtitleDelayToastBorder.Visibility = Visibility.Visible;
            }

            _subtitleDelayToastTimer ??= new System.Windows.Threading.DispatcherTimer();
            _subtitleDelayToastTimer.Stop();
            _subtitleDelayToastTimer.Interval = TimeSpan.FromMilliseconds(2000);
            _subtitleDelayToastTimer.Tick -= SubtitleDelayToastTimer_Tick;
            _subtitleDelayToastTimer.Tick += SubtitleDelayToastTimer_Tick;
            _subtitleDelayToastTimer.Start();
        }

        public void HideSubtitleDelayToast()
        {
            _subtitleDelayToastTimer?.Stop();
            if (_subtitleDelayToastOverlay != null)
            {
                TvOverlay.Remove(_subtitleDelayToastOverlay);
                _subtitleDelayToastOverlay = null;
            }
            if (SubtitleDelayToastBorder != null)
            {
                SubtitleDelayToastBorder.Visibility = Visibility.Collapsed;
            }
        }

        private void SubtitleDelayToastTimer_Tick(object? sender, EventArgs e)
        {
            HideSubtitleDelayToast();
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
                        fe.Name == "DuetRoleBar" ||
                        fe.Name == "SubtitleDelayToastBorder"))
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
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using UltimateKtv.Playback;

namespace UltimateKtv
{
    /// <summary>
    /// 捲動式音準導引帶（Pitch Guide Ribbon）WPF 繪圖元素：
    /// 繪製參考音高色塊、即時歌聲音高軌跡線、目前播放游標與分數徽章。
    /// 可直接顯示於 WPF 視窗，或交由 <see cref="ITvOverlay.ShowStatic"/> 合成至 libmpv OSD。
    /// </summary>
    public sealed class PitchGuideRibbonElement : FrameworkElement
    {
        private readonly List<PitchSample> _reference = new();
        private readonly Queue<(double TimeMs, double Midi, bool OnPitch)> _singerTrail = new();

        private double _currentTimeMs;
        private int _keyShiftSemitones;
        private LiveScoreSnapshot? _score;

        private double _minMidi = 48.0; // C3
        private double _maxMidi = 76.0; // E5

        public double LookbackMs { get; set; } = 1000.0;
        public double LookaheadMs { get; set; } = 3000.0;

        private static readonly Brush BgBrush;
        private static readonly Brush RefBlockBrush;
        private static readonly Brush CursorBrush;
        private static readonly Pen GridPen;
        private static readonly Pen OnPitchPen;
        private static readonly Pen OffPitchPen;
        private static readonly Typeface ScoreTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        static PitchGuideRibbonElement()
        {
            BgBrush = new SolidColorBrush(Color.FromArgb(150, 12, 16, 28));
            BgBrush.Freeze();
            RefBlockBrush = new SolidColorBrush(Color.FromArgb(200, 64, 196, 255));
            RefBlockBrush.Freeze();
            CursorBrush = new SolidColorBrush(Color.FromArgb(220, 255, 215, 64));
            CursorBrush.Freeze();

            GridPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 1.0);
            GridPen.Freeze();

            OnPitchPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 76, 255, 130)), 3.0);
            OnPitchPen.Freeze();

            OffPitchPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 110, 110)), 2.5);
            OffPitchPen.Freeze();
        }

        public void LoadReference(IReadOnlyList<PitchSample> frames)
        {
            _reference.Clear();
            _singerTrail.Clear();
            if (frames != null) _reference.AddRange(frames);

            // Auto-fit MIDI vertical range to song's vocal range
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var f in _reference)
            {
                if (f.F0Hz <= 0.0) continue;
                double m = YinPitchDetector.HzToMidi(f.F0Hz);
                if (m < lo) lo = m;
                if (m > hi) hi = m;
            }

            if (lo < hi)
            {
                _minMidi = Math.Floor(lo - 4.0);
                _maxMidi = Math.Ceiling(hi + 4.0);
            }
            else
            {
                _minMidi = 48.0;
                _maxMidi = 76.0;
            }

            InvalidateVisual();
        }

        public void Clear()
        {
            _reference.Clear();
            _singerTrail.Clear();
            _score = null;
            InvalidateVisual();
        }

        public void UpdateState(
            double currentTimeMs,
            double liveSingerF0Hz,
            LiveScoreSnapshot? score,
            int keyShiftSemitones)
        {
            _currentTimeMs = currentTimeMs;
            _score = score;
            _keyShiftSemitones = keyShiftSemitones;

            if (liveSingerF0Hz > 0.0)
            {
                double midi = YinPitchDetector.HzToMidi(liveSingerF0Hz);
                _singerTrail.Enqueue((currentTimeMs, midi, score?.IsOnPitch ?? false));
            }

            double cutoff = currentTimeMs - LookbackMs - 200.0;
            while (_singerTrail.Count > 0 && _singerTrail.Peek().TimeMs < cutoff)
                _singerTrail.Dequeue();

            InvalidateVisual();
        }

        public PitchGuideRibbonElement CreateDetachedSnapshot(double width, double height)
        {
            var copy = new PitchGuideRibbonElement
            {
                Width = width,
                Height = height,
                LookbackMs = LookbackMs,
                LookaheadMs = LookaheadMs,
                _minMidi = _minMidi,
                _maxMidi = _maxMidi,
                _currentTimeMs = _currentTimeMs,
                _keyShiftSemitones = _keyShiftSemitones,
                _score = _score
            };
            copy._reference.AddRange(_reference);
            foreach (var item in _singerTrail) copy._singerTrail.Enqueue(item);
            return copy;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : Height;
            if (double.IsNaN(w) || double.IsNaN(h) || w < 20 || h < 20) return;

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            // 1. MicNook-style translucent gradient panel with subtle border
            var bgGrad = new LinearGradientBrush(
                Color.FromArgb(165, 10, 14, 24),
                Color.FromArgb(110, 14, 20, 34),
                90.0);
            var borderPen = new Pen(new SolidColorBrush(Color.FromArgb(65, 120, 200, 255)), 1.0);
            dc.DrawRoundedRectangle(bgGrad, borderPen, new Rect(0, 0, w, h), 12, 12);

            double totalWindowMs = LookbackMs + LookaheadMs;
            double windowStartMs = _currentTimeMs - LookbackMs;
            double windowEndMs = _currentTimeMs + LookaheadMs;
            double midiRange = Math.Max(14.0, _maxMidi - _minMidi);

            // 2. Horizontal pitch gridlines + C3/C4/C5 octave labels
            int[] octaveMidis = { 48, 60, 72 }; // C3, C4, C5
            string[] octaveNames = { "C3", "C4", "C5" };
            for (int i = 0; i < octaveMidis.Length; i++)
            {
                if (octaveMidis[i] < _minMidi + 1 || octaveMidis[i] > _maxMidi - 1) continue;
                double gy = MidiToY(octaveMidis[i], h, midiRange);
                dc.DrawLine(GridPen, new Point(36, gy), new Point(w - 12, gy));
                var labelFt = new FormattedText(
                    octaveNames[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    ScoreTypeface, 11.0, new SolidColorBrush(Color.FromArgb(150, 180, 200, 225)), dpi);
                dc.DrawText(labelFt, new Point(8, gy - labelFt.Height * 0.5));
            }

            // 3. Merge adjacent reference frames into smooth MicNook-style capsule bars
            double barHeight = Math.Clamp(h / midiRange * 1.15, 7.0, 13.0);
            var capsuleFill = new SolidColorBrush(Color.FromArgb(135, 185, 225, 255));
            var capsuleStroke = new Pen(new SolidColorBrush(Color.FromArgb(220, 120, 220, 255)), 1.2);

            int idx = 0;
            while (idx < _reference.Count && _reference[idx].TimestampMs < windowStartMs - 100) idx++;

            while (idx < _reference.Count && _reference[idx].TimestampMs <= windowEndMs)
            {
                var startFrame = _reference[idx];
                if (startFrame.F0Hz <= 0.0) { idx++; continue; }

                double baseMidi = YinPitchDetector.HzToMidi(startFrame.F0Hz) + _keyShiftSemitones;
                double segStart = startFrame.TimestampMs;
                double segEnd = segStart + 25.0;
                double midiSum = baseMidi;
                int count = 1;
                idx++;

                while (idx < _reference.Count)
                {
                    var f = _reference[idx];
                    if (f.F0Hz <= 0.0 || f.TimestampMs - segEnd > 70.0) break;
                    double m = YinPitchDetector.HzToMidi(f.F0Hz) + _keyShiftSemitones;
                    if (Math.Abs(m - (midiSum / count)) > 0.85) break;
                    segEnd = f.TimestampMs + 25.0;
                    midiSum += m;
                    count++;
                    idx++;
                }

                // Filter out tiny <60ms noise blips
                if (segEnd - segStart < 60.0) continue;

                double avgMidi = midiSum / count;
                double x1 = Math.Clamp((segStart - windowStartMs) / totalWindowMs * w, 0, w);
                double x2 = Math.Clamp((segEnd - windowStartMs) / totalWindowMs * w, 0, w);
                double bw = x2 - x1;
                if (bw < 4.0) continue;

                double y = MidiToY(avgMidi, h, midiRange);
                dc.DrawRoundedRectangle(capsuleFill, capsuleStroke,
                    new Rect(x1, y - barHeight * 0.5, bw, barHeight), barHeight * 0.5, barHeight * 0.5);
            }

            // 4. Glowing vertical playhead cursor line + MicNook-style target pitch highlight box
            double cursorX = LookbackMs / totalWindowMs * w;
            var glowBrush = new LinearGradientBrush(
                Color.FromArgb(0, 64, 210, 255),
                Color.FromArgb(80, 64, 210, 255), 0.0);
            dc.DrawRectangle(glowBrush, null, new Rect(cursorX - 10, 4, 10, h - 8));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(230, 110, 230, 255)), null, new Rect(cursorX - 1.2, 4, 2.4, h - 8));

            // Highlight target pitch zone at playhead so singer sees exactly where to aim
            var targetFrame = FindReferenceAt(_currentTimeMs);
            if (targetFrame != null && targetFrame.F0Hz > 0.0)
            {
                double targetMidi = YinPitchDetector.HzToMidi(targetFrame.F0Hz) + _keyShiftSemitones;
                double ty = MidiToY(targetMidi, h, midiRange);
                var aimFill = new SolidColorBrush(Color.FromArgb(95, 255, 215, 64));
                var aimPen = new Pen(new SolidColorBrush(Color.FromArgb(240, 255, 230, 100)), 2.0);
                dc.DrawRoundedRectangle(aimFill, aimPen,
                    new Rect(cursorX - 14, ty - barHeight * 0.75, 28, barHeight * 1.5), 6, 6);
            }

            // 5. Live singer pitch glowing trail + live dot at playhead
            Point? prevPt = null;
            double prevT = 0;
            Point? latestPt = null;
            bool latestOnPitch = false;
            foreach (var pt in _singerTrail)
            {
                if (pt.TimeMs < windowStartMs || pt.TimeMs > windowEndMs) continue;
                double x = (pt.TimeMs - windowStartMs) / totalWindowMs * w;
                double y = MidiToY(pt.Midi, h, midiRange);
                var curPt = new Point(x, y);

                if (prevPt.HasValue && pt.TimeMs - prevT < 500.0)
                {
                    dc.DrawLine(pt.OnPitch ? OnPitchPen : OffPitchPen, prevPt.Value, curPt);
                }
                prevPt = curPt;
                prevT = pt.TimeMs;
                latestPt = curPt;
                latestOnPitch = pt.OnPitch;
            }

            if (latestPt.HasValue)
            {
                var dotColor = latestOnPitch ? Color.FromArgb(255, 76, 255, 130) : Color.FromArgb(255, 255, 110, 110);
                var glowColor = latestOnPitch ? Color.FromArgb(110, 76, 255, 130) : Color.FromArgb(110, 255, 110, 110);
                dc.DrawEllipse(new SolidColorBrush(glowColor), null, latestPt.Value, 10, 10);
                dc.DrawEllipse(new SolidColorBrush(dotColor), new Pen(Brushes.White, 1.5), latestPt.Value, 5, 5);
            }

            // 6. Score, mode badge, PERFECT/GREAT/GOOD rating & COMBO (top-right)
            if (_score != null)
            {
                string modeTag = _score.Mode == PitchScoringMode.Fun ? "歡唱" : "練歌";
                bool hasSinging = _score.PitchAccuracyPercent > 0.0 || _score.TimingAccuracyPercent > 0.0;
                string text = hasSinging ? $"{modeTag}  {_score.CurrentScore:F0} 分" : $"{modeTag}  --";
                var ft = new FormattedText(
                    text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    ScoreTypeface, 18.0, Brushes.White, dpi);
                dc.DrawText(ft, new Point(Math.Max(12, w - ft.Width - 18), 10));

                if (!string.IsNullOrEmpty(_score.RatingTag))
                {
                    var ratingBrush = _score.RatingTag == "PERFECT!"
                        ? new SolidColorBrush(Color.FromArgb(255, 255, 215, 64))
                        : (_score.RatingTag == "GREAT!"
                            ? new SolidColorBrush(Color.FromArgb(255, 76, 255, 130))
                            : new SolidColorBrush(Color.FromArgb(255, 100, 210, 255)));
                    var ratingFt = new FormattedText(
                        _score.RatingTag, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        ScoreTypeface, 22.0, ratingBrush, dpi);
                    dc.DrawText(ratingFt, new Point(Math.Max(12, w - ratingFt.Width - 18), 38));
                }

                if (_score.CurrentCombo >= 3)
                {
                    var comboFt = new FormattedText(
                        $"{_score.CurrentCombo} COMBO", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        ScoreTypeface, 16.0, new SolidColorBrush(Color.FromArgb(235, 255, 235, 150)), dpi);
                    dc.DrawText(comboFt, new Point(Math.Max(12, w - comboFt.Width - 18), 68));
                }
            }
        }

        private PitchSample? FindReferenceAt(double timeMs)
        {
            for (int i = 0; i < _reference.Count; i++)
            {
                if (Math.Abs(_reference[i].TimestampMs - timeMs) <= 60.0)
                    return _reference[i];
                if (_reference[i].TimestampMs > timeMs + 60.0) break;
            }
            return null;
        }

        private double MidiToY(double midi, double height, double midiRange)
        {
            double norm = Math.Clamp((midi - _minMidi) / midiRange, 0.0, 1.0);
            return height - (norm * (height - 16.0) + 8.0);
        }
    }

    /// <summary>
    /// 音準導引帶疊加控制器：
    /// 封裝 <see cref="PitchGuideRibbonElement"/> 與 <see cref="ITvOverlay"/>（含 <see cref="MpvTvOverlay"/>）的整合，
    /// 支援隨時開關切換並自動節流 OSD 點陣化頻率。
    /// </summary>
    public sealed class PitchGuideOverlay : IDisposable
    {
        private const string OverlaySlot = "pitch-guide";
        private const int MinOverlayRefreshMs = 66; // ~15 FPS for mpv OSD compositing

        private readonly ITvOverlay _tvOverlay;
        private readonly PitchGuideRibbonElement _ribbon;
        private TvOverlayItem? _activeItem;
        private long _lastOverlayTickMs;
        private bool _isEnabled;

        public PitchGuideOverlay(ITvOverlay tvOverlay, PitchGuideRibbonElement ribbon)
        {
            _tvOverlay = tvOverlay ?? throw new ArgumentNullException(nameof(tvOverlay));
            _ribbon = ribbon ?? throw new ArgumentNullException(nameof(ribbon));
            _ribbon.Visibility = Visibility.Collapsed;
        }

        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (_isEnabled == value) return;
                _isEnabled = value;

                if (!_isEnabled)
                {
                    RemoveOverlayItem();
                    _ribbon.Visibility = Visibility.Collapsed;
                }
                else
                {
                    // MpvTvOverlay.ShowStatic 點陣化需要元素為 Visible 才會觸發 WPF OnRender
                    _ribbon.Visibility = Visibility.Visible;
                }
            }
        }

        public void LoadReference(IReadOnlyList<PitchSample> frames)
        {
            _ribbon.LoadReference(frames);
        }

        public void Clear()
        {
            _ribbon.Clear();
            RemoveOverlayItem();
        }

        public void Update(
            double currentTimeMs,
            double liveSingerF0Hz,
            LiveScoreSnapshot? score,
            int keyShiftSemitones)
        {
            if (!_isEnabled) return;

            _ribbon.UpdateState(currentTimeMs, liveSingerF0Hz, score, keyShiftSemitones);

            if (_tvOverlay.IsComposited)
            {
                long now = Environment.TickCount64;
                if (now - _lastOverlayTickMs >= MinOverlayRefreshMs)
                {
                    _lastOverlayTickMs = now;
                    var parent = _ribbon.Parent as FrameworkElement;
                    double parentW = parent?.ActualWidth ?? 0;
                    double screenW = SystemParameters.PrimaryScreenWidth;
                    double baseW = Math.Max(parentW, screenW);
                    double w = baseW > 200 ? Math.Max(400.0, baseW - 48.0) : 1480.0;
                    double h = _ribbon.Height > 0 ? _ribbon.Height : 155.0;
                    var detached = _ribbon.CreateDetachedSnapshot(w, h);
                    var prev = _activeItem;
                    // 以 VideoContainer 為基準，固定下移 96 DIP 徹底避開最上方跑馬燈並滿版橫跨全螢幕寬
                    var anchor = parent ?? (FrameworkElement)_ribbon;
                    _activeItem = _tvOverlay.ShowDetached(detached, w, anchor, new Vector(24, 96));
                    if (prev != null) _tvOverlay.Remove(prev);
                }
            }
        }

        private void RemoveOverlayItem()
        {
            if (_activeItem != null)
            {
                _tvOverlay.Remove(_activeItem);
                _activeItem = null;
            }
        }

        public void Dispose()
        {
            RemoveOverlayItem();
        }
    }
}

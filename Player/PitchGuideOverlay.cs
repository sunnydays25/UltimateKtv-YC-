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

            // 1. Translucent ribbon background
            dc.DrawRoundedRectangle(BgBrush, null, new Rect(0, 0, w, h), 8, 8);

            double totalWindowMs = LookbackMs + LookaheadMs;
            double windowStartMs = _currentTimeMs - LookbackMs;
            double windowEndMs = _currentTimeMs + LookaheadMs;
            double midiRange = Math.Max(12.0, _maxMidi - _minMidi);

            // 2. Horizontal pitch guide gridlines
            for (int i = 1; i <= 3; i++)
            {
                double gy = h * i / 4.0;
                dc.DrawLine(GridPen, new Point(0, gy), new Point(w, gy));
            }

            // 3. Reference pitch blocks
            double blockHeight = Math.Max(4.0, h / midiRange * 0.9);
            for (int i = 0; i < _reference.Count; i++)
            {
                var s = _reference[i];
                if (s.TimestampMs < windowStartMs) continue;
                if (s.TimestampMs > windowEndMs) break;
                if (s.F0Hz <= 0.0) continue;

                double refMidi = YinPitchDetector.HzToMidi(s.F0Hz) + _keyShiftSemitones;
                double x = (s.TimestampMs - windowStartMs) / totalWindowMs * w;
                double y = MidiToY(refMidi, h, midiRange);

                double nextT = (i + 1 < _reference.Count && _reference[i + 1].F0Hz > 0.0)
                    ? Math.Min(_reference[i + 1].TimestampMs, s.TimestampMs + 45.0)
                    : s.TimestampMs + 25.0;
                double bw = Math.Max(2.5, (nextT - s.TimestampMs) / totalWindowMs * w);

                dc.DrawRoundedRectangle(RefBlockBrush, null, new Rect(x, y - blockHeight * 0.5, bw, blockHeight), 2, 2);
            }

            // 4. Playhead cursor line
            double cursorX = LookbackMs / totalWindowMs * w;
            dc.DrawRectangle(CursorBrush, null, new Rect(cursorX - 1.5, 0, 3.0, h));

            // 5. Live singer pitch trail
            Point? prevPt = null;
            double prevT = 0;
            foreach (var pt in _singerTrail)
            {
                if (pt.TimeMs < windowStartMs || pt.TimeMs > windowEndMs) continue;
                double x = (pt.TimeMs - windowStartMs) / totalWindowMs * w;
                double y = MidiToY(pt.Midi, h, midiRange);
                var curPt = new Point(x, y);

                if (prevPt.HasValue && pt.TimeMs - prevT < 120.0)
                {
                    dc.DrawLine(pt.OnPitch ? OnPitchPen : OffPitchPen, prevPt.Value, curPt);
                }
                prevPt = curPt;
                prevT = pt.TimeMs;
            }

            // 6. Score & mode badge (top-right)
            if (_score != null)
            {
                string modeTag = _score.Mode == PitchScoringMode.Fun ? "歡唱" : "練歌";
                string text = $"{modeTag}  {_score.CurrentScore:F0}";
                var ft = new FormattedText(
                    text,
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    ScoreTypeface,
                    16.0,
                    Brushes.White,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);

                dc.DrawText(ft, new Point(Math.Max(8, w - ft.Width - 12), 6));
            }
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
                    double w = _ribbon.ActualWidth > 0 ? _ribbon.ActualWidth : (_ribbon.Width > 0 ? _ribbon.Width : 760.0);
                    double h = _ribbon.ActualHeight > 0 ? _ribbon.ActualHeight : (_ribbon.Height > 0 ? _ribbon.Height : 110.0);
                    var detached = _ribbon.CreateDetachedSnapshot(w, h);
                    var prev = _activeItem;
                    _activeItem = _tvOverlay.ShowDetached(detached, w, _ribbon, new Vector(0, 0));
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

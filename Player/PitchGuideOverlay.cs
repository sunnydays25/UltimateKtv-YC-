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
    /// 採用 250 DIP 擴展透明畫布，核心音準帶置於 Y=18..156，
    /// 上下透明區域讓 3D 霓虹分數銘牌、PERFECT!! 爆裂評等、衝擊波與星芒粒子「破出螢幕邊框」。
    /// </summary>
    public sealed class PitchGuideRibbonElement : FrameworkElement
    {
        private readonly record struct ParticleSeed(
            double AngleRad,
            double Speed,
            double Size,
            double HueOffset,
            double SpinSpeed,
            bool IsDiamond);

        private const double RibbonTop = 18.0;
        private const double RibbonHeight = 138.0;
        private const double RibbonBottom = RibbonTop + RibbonHeight; // 156.0
        private const double BurstDurationMs = 950.0;
        private const double ScorePopDurationMs = 300.0;
        private const double PreviewDurationMs = 1150.0;

        private readonly List<PitchSample> _reference = new();
        private readonly Queue<(double TimeMs, double Midi, bool OnPitch)> _singerTrail = new();

        private double _currentTimeMs;
        private int _keyShiftSemitones;
        private double _liveSingerMidi;
        private LiveScoreSnapshot? _score;

        // Score Plaque animation state
        private int _lastDisplayedIntScore = -1;
        private long _scorePopTickMs;
        private int _scoreDeltaSign; // +1 up, -1 down, 0 none

        // Timed Screen-Popping Callout Burst state
        private int _activeBurstEventId;
        private string _activeBurstTag = "";
        private int _activeBurstCombo;
        private long _activeBurstStartTickMs;

        // Preview / QA burst state
        private long _previewUntilTickMs;
        private LiveScoreSnapshot? _previewScoreSnapshot;
        private int _localPreviewEventSeq = 1_000_000;

        private double _minMidi = 48.0; // C3
        private double _maxMidi = 76.0; // E5

        public double LookbackMs { get; set; } = 1000.0;
        public double LookaheadMs { get; set; } = 3000.0;

        private static readonly Pen GridPen;
        private static readonly Pen OnPitchPen;
        private static readonly Pen OnPitchGlowPen;
        private static readonly Pen OffPitchPen;
        private static readonly Pen OffPitchGlowPen;
        private static readonly Typeface UiTypeface;
        private static readonly Typeface HeroDigitTypeface;
        private static readonly Typeface CalloutTypeface;
        private static readonly Typeface ComboTypeface;
        private static readonly ParticleSeed[] BurstParticles;
        private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        public static string MidiToNoteName(double midi)
        {
            if (!double.IsFinite(midi) || midi <= 0.0) return string.Empty;
            int rounded = (int)Math.Round(midi);
            int noteIdx = ((rounded % 12) + 12) % 12;
            int octave = (rounded / 12) - 1;
            return $"{NoteNames[noteIdx]}{octave}";
        }

        static PitchGuideRibbonElement()
        {
            GridPen = new Pen(new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)), 1.0);
            GridPen.Freeze();

            OnPitchGlowPen = new Pen(new SolidColorBrush(Color.FromArgb(100, 76, 255, 130)), 7.0)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            OnPitchGlowPen.Freeze();

            OnPitchPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 86, 255, 148)), 3.2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            OnPitchPen.Freeze();

            OffPitchGlowPen = new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 92, 118)), 6.0)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            OffPitchGlowPen.Freeze();

            OffPitchPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 110, 128)), 2.6)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            OffPitchPen.Freeze();

            UiTypeface = new Typeface(new FontFamily("Microsoft JhengHei, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            HeroDigitTypeface = new Typeface(new FontFamily("Segoe UI Black, Microsoft JhengHei"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
            CalloutTypeface = new Typeface(new FontFamily("Segoe UI Black, Microsoft JhengHei"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
            ComboTypeface = new Typeface(new FontFamily("Segoe UI Black, Microsoft JhengHei"), FontStyles.Italic, FontWeights.ExtraBold, FontStretches.Normal);

            // Deterministic 14 radial particle seeds (stars & diamonds)
            BurstParticles = new ParticleSeed[14];
            var rng = new Random(20261225);
            for (int i = 0; i < BurstParticles.Length; i++)
            {
                double baseAngle = (Math.PI * 2.0 * i) / BurstParticles.Length;
                double jitter = (rng.NextDouble() - 0.5) * 0.28;
                double speed = 82.0 + rng.NextDouble() * 68.0;
                double size = 6.5 + rng.NextDouble() * 6.0;
                double hueOffset = (rng.NextDouble() - 0.5) * 30.0;
                double spin = (rng.NextDouble() - 0.5) * 6.0;
                bool isDiamond = (i % 3 == 1);
                BurstParticles[i] = new ParticleSeed(baseAngle + jitter, speed, size, hueOffset, spin, isDiamond);
            }
        }

        public bool IsBurstActive(long nowMs)
        {
            if (_activeBurstEventId == 0 || string.IsNullOrEmpty(_activeBurstTag)) return false;
            double age = nowMs - _activeBurstStartTickMs;
            return age >= 0.0 && age <= BurstDurationMs;
        }

        public bool IsScorePopActive(long nowMs)
        {
            if (_scorePopTickMs == 0) return false;
            double age = nowMs - _scorePopTickMs;
            return age >= 0.0 && age <= ScorePopDurationMs;
        }

        public bool IsPreviewActive(long nowMs) => _previewUntilTickMs > nowMs && _previewScoreSnapshot != null;

        public void LoadReference(IReadOnlyList<PitchSample> frames)
        {
            _reference.Clear();
            _singerTrail.Clear();
            if (frames != null) _reference.AddRange(frames);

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
            _liveSingerMidi = 0.0;
            _score = null;
            _lastDisplayedIntScore = -1;
            _scorePopTickMs = 0;
            _scoreDeltaSign = 0;
            _activeBurstEventId = 0;
            _activeBurstTag = "";
            _activeBurstCombo = 0;
            _activeBurstStartTickMs = 0;
            _previewUntilTickMs = 0;
            _previewScoreSnapshot = null;
            InvalidateVisual();
        }

        public void UpdateState(
            double currentTimeMs,
            double liveSingerF0Hz,
            LiveScoreSnapshot? score,
            int keyShiftSemitones)
        {
            long now = Environment.TickCount64;
            _currentTimeMs = currentTimeMs;
            _score = score;
            _keyShiftSemitones = keyShiftSemitones;

            if (score != null)
            {
                // Detect discrete timed rating burst event
                if (score.RatingEventId > 0 && score.RatingEventId != _activeBurstEventId && !string.IsNullOrEmpty(score.RatingTag))
                {
                    _activeBurstEventId = score.RatingEventId;
                    _activeBurstTag = score.RatingTag;
                    _activeBurstCombo = score.CurrentCombo;
                    _activeBurstStartTickMs = now;
                }

                // Detect integer score change for 300ms spring punch
                if (score.HasStartedSinging)
                {
                    int intScore = (int)Math.Round(score.CurrentScore);
                    if (_lastDisplayedIntScore >= 0 && intScore != _lastDisplayedIntScore)
                    {
                        _scoreDeltaSign = intScore > _lastDisplayedIntScore ? 1 : -1;
                        _scorePopTickMs = now;
                    }
                    _lastDisplayedIntScore = intScore;
                }
            }

            if (liveSingerF0Hz > 0.0)
            {
                double midi = YinPitchDetector.HzToMidi(liveSingerF0Hz);
                _liveSingerMidi = midi;
                _singerTrail.Enqueue((currentTimeMs, midi, score?.IsOnPitch ?? false));
            }
            else
            {
                _liveSingerMidi = 0.0;
            }

            double cutoff = currentTimeMs - LookbackMs - 200.0;
            while (_singerTrail.Count > 0 && _singerTrail.Peek().TimeMs < cutoff)
                _singerTrail.Dequeue();

            InvalidateVisual();
        }

        public void UpdateAnimationTime(double interpolatedTimeMs)
        {
            long now = Environment.TickCount64;
            _currentTimeMs = interpolatedTimeMs;

            if (_previewUntilTickMs > 0 && now >= _previewUntilTickMs)
            {
                _previewUntilTickMs = 0;
                _previewScoreSnapshot = null;
                if (_score != null && _score.HasStartedSinging)
                {
                    _lastDisplayedIntScore = (int)Math.Round(_score.CurrentScore);
                }
                else
                {
                    _lastDisplayedIntScore = -1;
                }
            }

            InvalidateVisual();
        }

        public void TriggerPreviewBurst(double demoScore = 92.0, string tag = "PERFECT!!", int combo = 18)
        {
            long now = Environment.TickCount64;
            int eventId = ++_localPreviewEventSeq;

            _previewUntilTickMs = now + (long)PreviewDurationMs;
            _previewScoreSnapshot = new LiveScoreSnapshot(
                CurrentScore: demoScore,
                PhraseScore: demoScore,
                PitchAccuracyPercent: 92.0,
                TimingAccuracyPercent: 95.0,
                CentsError: 8.0,
                IsOnPitch: true,
                Mode: _score?.Mode ?? PitchScoringMode.Fun,
                CurrentCombo: combo,
                MaxCombo: Math.Max(combo, _score?.MaxCombo ?? 0),
                RatingTag: tag,
                RatingEventId: eventId,
                FinalScore: demoScore,
                CoveragePercent: 94.0,
                HasStartedSinging: true,
                ScoreDelta: 2.0);

            _activeBurstEventId = eventId;
            _activeBurstTag = tag;
            _activeBurstCombo = combo;
            _activeBurstStartTickMs = now;

            _lastDisplayedIntScore = (int)Math.Round(demoScore);
            _scoreDeltaSign = 1;
            _scorePopTickMs = now;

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
                _liveSingerMidi = _liveSingerMidi,
                _score = _score,
                _lastDisplayedIntScore = _lastDisplayedIntScore,
                _scorePopTickMs = _scorePopTickMs,
                _scoreDeltaSign = _scoreDeltaSign,
                _activeBurstEventId = _activeBurstEventId,
                _activeBurstTag = _activeBurstTag,
                _activeBurstCombo = _activeBurstCombo,
                _activeBurstStartTickMs = _activeBurstStartTickMs,
                _previewUntilTickMs = _previewUntilTickMs,
                _previewScoreSnapshot = _previewScoreSnapshot
            };
            copy._reference.AddRange(_reference);
            foreach (var item in _singerTrail) copy._singerTrail.Enqueue(item);
            return copy;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : Height;
            if (double.IsNaN(w) || double.IsNaN(h) || w < 40 || h < 180) return;

            long now = Environment.TickCount64;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            LiveScoreSnapshot? displayScore = (_previewUntilTickMs > now && _previewScoreSnapshot != null)
                ? _previewScoreSnapshot
                : _score;

            // 1. Dark translucent rounded Pitch Ribbon box inside Y = 18..156
            //    (0..18 above and 156..250 below stay 100% transparent for 3D pop-outs!)
            var ribbonRect = new Rect(0, RibbonTop, w, RibbonHeight);
            var bgGrad = new LinearGradientBrush(
                Color.FromArgb(182, 8, 12, 24),
                Color.FromArgb(132, 12, 18, 34),
                90.0);
            var borderPen = new Pen(new SolidColorBrush(Color.FromArgb(95, 90, 200, 255)), 1.4);
            dc.DrawRoundedRectangle(bgGrad, borderPen, ribbonRect, 14, 14);

            // Subtle top inner glass sheen inside ribbon
            var sheenGrad = new LinearGradientBrush(
                Color.FromArgb(36, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                90.0);
            dc.DrawRoundedRectangle(sheenGrad, null, new Rect(4, RibbonTop + 2, w - 8, 22), 10, 10);

            double totalWindowMs = LookbackMs + LookaheadMs;
            double windowStartMs = _currentTimeMs - LookbackMs;
            double windowEndMs = _currentTimeMs + LookaheadMs;
            double midiRange = Math.Max(14.0, _maxMidi - _minMidi);
            double cursorX = LookbackMs / totalWindowMs * w;

            // Clip ribbon interior so notes/trails never spill outside the glass box
            var clipGeo = new RectangleGeometry(new Rect(2, RibbonTop + 2, w - 4, RibbonHeight - 4), 12, 12);
            dc.PushClip(clipGeo);

            // Subtle stage aurora accent wash across ribbon interior
            var auroraGrad = new LinearGradientBrush(
                Color.FromArgb(26, 99, 102, 241),
                Color.FromArgb(18, 14, 165, 233),
                0.0);
            dc.DrawRectangle(auroraGrad, null, new Rect(0, RibbonTop, w, RibbonHeight));

            // 2. Horizontal pitch gridlines + C3/C4/C5 octave labels
            int[] octaveMidis = { 48, 60, 72 };
            string[] octaveNames = { "C3", "C4", "C5" };
            var labelBrush = new SolidColorBrush(Color.FromArgb(155, 185, 210, 238));
            for (int i = 0; i < octaveMidis.Length; i++)
            {
                if (octaveMidis[i] < _minMidi + 1 || octaveMidis[i] > _maxMidi - 1) continue;
                double gy = MidiToY(octaveMidis[i], midiRange);
                dc.DrawLine(GridPen, new Point(38, gy), new Point(w - 14, gy));
                var labelFt = new FormattedText(
                    octaveNames[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    UiTypeface, 10.5, labelBrush, dpi);
                dc.DrawText(labelFt, new Point(10, gy - labelFt.Height * 0.5));
            }

            // 3. Reference pitch capsule bars (sleek translucent glass with crisp glowing rim)
            double barHeight = Math.Clamp(RibbonHeight / midiRange * 0.95, 6.0, 10.5);
            var capsuleFill = new LinearGradientBrush(
                Color.FromArgb(178, 125, 211, 252),
                Color.FromArgb(120, 14, 116, 144),
                90.0);
            var capsuleGlow = new Pen(new SolidColorBrush(Color.FromArgb(52, 56, 189, 248)), 3.2);
            var capsuleStroke = new Pen(new SolidColorBrush(Color.FromArgb(232, 196, 241, 255)), 1.0);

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

                if (segEnd - segStart < 60.0) continue;

                double avgMidi = midiSum / count;
                double x1 = Math.Clamp((segStart - windowStartMs) / totalWindowMs * w, 0, w);
                double x2 = Math.Clamp((segEnd - windowStartMs) / totalWindowMs * w, 0, w);
                double bw = x2 - x1;
                if (bw < 4.0) continue;

                double y = MidiToY(avgMidi, midiRange);
                var barRect = new Rect(x1, y - barHeight * 0.5, bw, barHeight);
                dc.DrawRoundedRectangle(null, capsuleGlow, barRect, barHeight * 0.5, barHeight * 0.5);
                dc.DrawRoundedRectangle(capsuleFill, capsuleStroke, barRect, barHeight * 0.5, barHeight * 0.5);
            }

            // 4. Playhead cursor line spanning Y = 22..152 + target pitch aim box
            var glowBrush = new LinearGradientBrush(
                Color.FromArgb(0, 56, 189, 248),
                Color.FromArgb(95, 56, 189, 248), 0.0);
            dc.DrawRectangle(glowBrush, null, new Rect(cursorX - 14, 22, 14, 130));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(240, 125, 232, 255)), null, new Rect(cursorX - 1.4, 22, 2.8, 130));

            var targetFrame = FindReferenceAt(_currentTimeMs);
            if (targetFrame != null && targetFrame.F0Hz > 0.0)
            {
                double targetMidi = YinPitchDetector.HzToMidi(targetFrame.F0Hz) + _keyShiftSemitones;
                double ty = MidiToY(targetMidi, midiRange);
                var aimFill = new SolidColorBrush(Color.FromArgb(95, 255, 215, 64));
                var aimPen = new Pen(new SolidColorBrush(Color.FromArgb(245, 255, 232, 102)), 2.0);
                dc.DrawRoundedRectangle(aimFill, aimPen,
                    new Rect(cursorX - 15, ty - barHeight * 0.78, 30, barHeight * 1.56), 6, 6);
            }

            // 5. Live singer pitch glowing trail + dot
            Point? prevPt = null;
            double prevT = 0;
            Point? latestPt = null;
            bool latestOnPitch = false;
            foreach (var pt in _singerTrail)
            {
                if (pt.TimeMs < windowStartMs || pt.TimeMs > windowEndMs) continue;
                double x = (pt.TimeMs - windowStartMs) / totalWindowMs * w;
                double y = MidiToY(pt.Midi, midiRange);
                var curPt = new Point(x, y);

                if (prevPt.HasValue && pt.TimeMs - prevT < 500.0)
                {
                    dc.DrawLine(pt.OnPitch ? OnPitchGlowPen : OffPitchGlowPen, prevPt.Value, curPt);
                    dc.DrawLine(pt.OnPitch ? OnPitchPen : OffPitchPen, prevPt.Value, curPt);
                }
                prevPt = curPt;
                prevT = pt.TimeMs;
                latestPt = curPt;
                latestOnPitch = pt.OnPitch;
            }

            if (latestPt.HasValue)
            {
                var dotColor = latestOnPitch ? Color.FromArgb(255, 86, 255, 148) : Color.FromArgb(255, 255, 110, 128);
                var glowColor = latestOnPitch ? Color.FromArgb(120, 86, 255, 148) : Color.FromArgb(115, 255, 110, 128);
                dc.DrawEllipse(new SolidColorBrush(glowColor), null, latestPt.Value, 11, 11);
                dc.DrawEllipse(new SolidColorBrush(dotColor), new Pen(Brushes.White, 1.8), latestPt.Value, 5.2, 5.2);
            }

            dc.Pop(); // End ribbon clip — everything below breaks out beyond ribbon borders!

            // 6. Deluxe 3D Neon Glass Live Score Plaque (Top-Right, breaking above Y=18!)
            DrawScorePlaque(dc, w, displayScore, now, dpi);

            // 7. Timed Screen-Popping Callout Burst (breaking below Y=156 into 156..248!)
            DrawCalloutBurst(dc, w, cursorX, now, dpi);
        }

        private void DrawScorePlaque(DrawingContext dc, double w, LiveScoreSnapshot? score, long now, double dpi)
        {
            const double plaqueW = 240.0;
            const double plaqueH = 74.0;
            double px = Math.Max(12.0, w - 252.0);
            const double py = 2.0;
            var rect = new Rect(px, py, plaqueW, plaqueH);

            bool hasStarted = score != null && score.HasStartedSinging;
            double scoreVal = score?.CurrentScore ?? 0.0;
            int combo = score?.CurrentCombo ?? 0;
            PitchScoringMode mode = score?.Mode ?? PitchScoringMode.Fun;

            Color rimColor, glowBase, gradTop, gradMid, gradBot;
            if (!hasStarted)
            {
                rimColor = Color.FromArgb(220, 100, 116, 139);
                glowBase = Color.FromArgb(120, 56, 189, 248);
                gradTop = Color.FromArgb(255, 226, 232, 240);
                gradMid = Color.FromArgb(255, 148, 163, 184);
                gradBot = Color.FromArgb(255, 100, 116, 139);
            }
            else if (scoreVal >= 88.0)
            {
                rimColor = Color.FromArgb(255, 255, 215, 64);
                glowBase = Color.FromArgb(150, 255, 180, 0);
                gradTop = Color.FromArgb(255, 255, 251, 235);
                gradMid = Color.FromArgb(255, 255, 215, 64);
                gradBot = Color.FromArgb(255, 245, 158, 11);
            }
            else if (scoreVal >= 75.0)
            {
                rimColor = Color.FromArgb(255, 56, 189, 248);
                glowBase = Color.FromArgb(145, 14, 165, 233);
                gradTop = Color.FromArgb(255, 240, 249, 255);
                gradMid = Color.FromArgb(255, 56, 189, 248);
                gradBot = Color.FromArgb(255, 2, 132, 199);
            }
            else
            {
                rimColor = Color.FromArgb(255, 251, 113, 133);
                glowBase = Color.FromArgb(140, 225, 29, 72);
                gradTop = Color.FromArgb(255, 255, 241, 242);
                gradMid = Color.FromArgb(255, 251, 113, 133);
                gradBot = Color.FromArgb(255, 225, 29, 72);
            }

            // Soft outer neon glow layers
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(46, glowBase.R, glowBase.G, glowBase.B)), 10.0), rect, 16, 16);
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(95, glowBase.R, glowBase.G, glowBase.B)), 5.0), rect, 16, 16);

            // Translucent dark glass body + neon rim
            var glassFill = new LinearGradientBrush(
                Color.FromArgb(236, 10, 15, 30),
                Color.FromArgb(218, 18, 25, 46),
                90.0);
            dc.DrawRoundedRectangle(glassFill, new Pen(new SolidColorBrush(rimColor), 2.2), rect, 15, 15);

            // Top specular glass highlight
            var topHighlight = new LinearGradientBrush(
                Color.FromArgb(52, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                90.0);
            dc.DrawRoundedRectangle(topHighlight, null, new Rect(px + 3, py + 2, plaqueW - 6, 22), 13, 13);

            // Left side: glowing mode pill
            var pillRect = new Rect(px + 12, py + 9, 92, 23);
            var pillFill = new LinearGradientBrush(
                Color.FromArgb(115, glowBase.R, glowBase.G, glowBase.B),
                Color.FromArgb(55, glowBase.R, glowBase.G, glowBase.B),
                90.0);
            dc.DrawRoundedRectangle(pillFill, new Pen(new SolidColorBrush(Color.FromArgb(200, rimColor.R, rimColor.G, rimColor.B)), 1.2), pillRect, 11.5, 11.5);

            string modeText = mode == PitchScoringMode.Fun ? "🎤 歡唱" : "🎯 練歌";
            var modeFt = new FormattedText(modeText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                UiTypeface, 12.5, Brushes.White, dpi);
            dc.DrawText(modeFt, new Point(
                pillRect.X + (pillRect.Width - modeFt.Width) * 0.5,
                pillRect.Y + (pillRect.Height - modeFt.Height) * 0.5));

            // Left middle: live detected singer note micro-label (e.g. "你的音 A3")
            double displayMidi = _liveSingerMidi > 0.0
                ? _liveSingerMidi
                : (IsPreviewActive(now) ? 57.0 : 0.0);
            if (displayMidi > 0.0)
            {
                string noteName = MidiToNoteName(displayMidi);
                if (!string.IsNullOrEmpty(noteName))
                {
                    bool onPitch = score?.IsOnPitch == true;
                    var noteColor = onPitch
                        ? Color.FromArgb(245, 134, 239, 172)
                        : Color.FromArgb(235, 186, 230, 253);
                    var noteFt = new FormattedText($"你的音 {noteName}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        UiTypeface, 11.5, new SolidColorBrush(noteColor), dpi);
                    dc.DrawText(noteFt, new Point(
                        pillRect.X + (pillRect.Width - noteFt.Width) * 0.5,
                        py + 35.0));
                }
            }

            // Left bottom: mini Combo Heat Bar (fills up to combo 25)
            var barBg = new Rect(px + 12, py + 55, 92, 8);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(150, 30, 41, 59)),
                new Pen(new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), 0.8), barBg, 4, 4);

            double comboFrac = Math.Clamp(combo / 25.0, 0.0, 1.0);
            if (comboFrac > 0.01)
            {
                double fillW = Math.Max(6.0, barBg.Width * comboFrac);
                var heatGrad = new LinearGradientBrush(
                    Color.FromArgb(255, 255, 87, 34),
                    Color.FromArgb(255, 255, 215, 64),
                    0.0);
                var fillRect = new Rect(barBg.X, barBg.Y, fillW, barBg.Height);
                if (combo >= 5)
                {
                    dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(95, 255, 160, 0)), 4.0), fillRect, 4, 4);
                }
                dc.DrawRoundedRectangle(heatGrad, null, fillRect, 4, 4);
            }

            // Right side: Hero 3D Vector Score Digits (38pt bold italic)
            string digitStr = hasStarted ? $"{Math.Round(scoreVal):F0}" : "--";
            double popScale = 1.0;
            double deltaAlpha = 0.0;
            if (_scorePopTickMs > 0)
            {
                double popAge = now - _scorePopTickMs;
                if (popAge >= 0.0 && popAge <= ScorePopDurationMs)
                {
                    double t = popAge / ScorePopDurationMs;
                    if (_scoreDeltaSign > 0)
                    {
                        // Spring scale punch: 1.0 -> 1.32 -> 1.0
                        popScale = t < 0.30
                            ? 1.0 + 0.32 * (t / 0.30)
                            : 1.32 - 0.32 * ((t - 0.30) / 0.70);
                    }
                    else if (_scoreDeltaSign < 0)
                    {
                        // Subtle dip pulse: 1.0 -> 0.90 -> 1.0
                        popScale = t < 0.30
                            ? 1.0 - 0.10 * (t / 0.30)
                            : 0.90 + 0.10 * ((t - 0.30) / 0.70);
                    }
                    deltaAlpha = 1.0 - t * 0.55;
                }
            }

            // Build score digit geometry
            var digitFt = new FormattedText(digitStr, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HeroDigitTypeface, 38.0, Brushes.White, dpi);
            var digitGeo = digitFt.BuildGeometry(new Point(0, 0));
            var digitBounds = digitGeo.Bounds;

            double digitCenterX = hasStarted ? (px + plaqueW - 64.0) : (px + plaqueW - 60.0);
            double digitCenterY = py + plaqueH * 0.5 - 1.0;

            dc.PushTransform(new TranslateTransform(digitCenterX, digitCenterY));
            if (Math.Abs(popScale - 1.0) > 0.001)
            {
                dc.PushTransform(new ScaleTransform(popScale, popScale));
            }
            dc.PushTransform(new TranslateTransform(
                -(digitBounds.X + digitBounds.Width * 0.5),
                -(digitBounds.Y + digitBounds.Height * 0.5)));

            // Layer 1: Dark 3D extrusion shadow (+3, +4)
            dc.PushTransform(new TranslateTransform(3.0, 4.0));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(224, 5, 3, 12)),
                new Pen(new SolidColorBrush(Color.FromArgb(224, 5, 3, 12)), 3.2) { LineJoin = PenLineJoin.Round }, digitGeo);
            dc.Pop();

            // Layer 2: Neon outer glow pen (7px)
            dc.DrawGeometry(null,
                new Pen(new SolidColorBrush(Color.FromArgb(128, glowBase.R, glowBase.G, glowBase.B)), 7.0) { LineJoin = PenLineJoin.Round }, digitGeo);

            // Layer 3: Dark arcade contour pen (3.5px)
            dc.DrawGeometry(null,
                new Pen(new SolidColorBrush(Color.FromArgb(255, 10, 6, 20)), 3.5) { LineJoin = PenLineJoin.Round }, digitGeo);

            // Layer 4: 3-stop metallic vertical LinearGradientBrush fill
            var metalFill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(gradTop, 0.0),
                    new GradientStop(gradMid, 0.52),
                    new GradientStop(gradBot, 1.0)
                }
            };
            dc.DrawGeometry(metalFill, null, digitGeo);

            dc.Pop(); // center offset
            if (Math.Abs(popScale - 1.0) > 0.001) dc.Pop(); // scale
            dc.Pop(); // translate

            // Unit "分"
            if (hasStarted)
            {
                var unitFt = new FormattedText("分", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    UiTypeface, 14.5, new SolidColorBrush(Color.FromArgb(235, 226, 232, 240)), dpi);
                dc.DrawText(unitFt, new Point(px + plaqueW - 28.0, py + 36.0));
            }

            // Delta arrow indicator (▲ gold / ▼ coral) during 300ms pop
            if (deltaAlpha > 0.01 && _scoreDeltaSign != 0 && hasStarted)
            {
                string arrow = _scoreDeltaSign > 0 ? "▲" : "▼";
                var arrowColor = _scoreDeltaSign > 0
                    ? Color.FromArgb((byte)(255 * deltaAlpha), 255, 215, 64)
                    : Color.FromArgb((byte)(255 * deltaAlpha), 251, 113, 133);
                var arrowFt = new FormattedText(arrow, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    UiTypeface, 13.0, new SolidColorBrush(arrowColor), dpi);
                dc.DrawText(arrowFt, new Point(px + plaqueW - 28.0, py + 14.0));
            }
        }

        private void DrawCalloutBurst(DrawingContext dc, double w, double cursorX, long now, double dpi)
        {
            if (_activeBurstEventId == 0 || string.IsNullOrEmpty(_activeBurstTag)) return;
            double ageMs = now - _activeBurstStartTickMs;
            // HARD EXPIRATION: draw NOTHING outside 0..950ms
            if (ageMs < 0.0 || ageMs > BurstDurationMs) return;

            double cx = Math.Clamp(cursorX + 170.0, 260.0, Math.Max(260.0, w - 320.0));
            const double cy = 152.0;

            // Color palette by rating tag
            Color topCol, midCol, botCol, glowCol, flashCol;
            if (_activeBurstTag.StartsWith("PERFECT", StringComparison.OrdinalIgnoreCase))
            {
                topCol = Color.FromArgb(255, 255, 255, 240);
                midCol = Color.FromArgb(255, 255, 215, 64);
                botCol = Color.FromArgb(255, 255, 109, 0);
                glowCol = Color.FromArgb(255, 255, 152, 0);
                flashCol = Color.FromArgb(255, 255, 248, 200);
            }
            else if (_activeBurstTag.StartsWith("GREAT", StringComparison.OrdinalIgnoreCase))
            {
                topCol = Color.FromArgb(255, 240, 255, 248);
                midCol = Color.FromArgb(255, 105, 240, 174);
                botCol = Color.FromArgb(255, 0, 200, 83);
                glowCol = Color.FromArgb(255, 0, 230, 118);
                flashCol = Color.FromArgb(255, 210, 255, 232);
            }
            else
            {
                topCol = Color.FromArgb(255, 240, 249, 255);
                midCol = Color.FromArgb(255, 125, 211, 252);
                botCol = Color.FromArgb(255, 2, 132, 199);
                glowCol = Color.FromArgb(255, 56, 189, 248);
                flashCol = Color.FromArgb(255, 224, 242, 254);
            }

            // 3-Phase kinematics (0..150, 150..680, 680..950)
            double scale;
            double opacity;
            double yOffset = 0.0;
            if (ageMs <= 150.0)
            {
                double t = ageMs / 150.0;
                if (t < 0.55)
                {
                    double u = t / 0.55;
                    scale = 0.35 + (1.48 - 0.35) * (1.0 - Math.Pow(1.0 - u, 2.2));
                }
                else
                {
                    double u = (t - 0.55) / 0.45;
                    scale = 1.48 + (1.15 - 1.48) * u;
                }
                opacity = Math.Clamp(t * 2.5, 0.25, 1.0);
            }
            else if (ageMs <= 680.0)
            {
                scale = 1.15;
                opacity = 1.0;
            }
            else
            {
                double t = (ageMs - 680.0) / (BurstDurationMs - 680.0);
                scale = 1.15 + (1.42 - 1.15) * t;
                yOffset = -16.0 * t;
                opacity = Math.Clamp(1.0 - t, 0.0, 1.0);
            }

            // Phase 1: White-hot radial flash (0..220ms)
            if (ageMs <= 220.0)
            {
                double ft = ageMs / 220.0;
                double flashR = 24.0 + 96.0 * ft;
                byte flashA = (byte)(210 * (1.0 - ft));
                var flashBrush = new RadialGradientBrush(
                    Color.FromArgb(flashA, 255, 255, 255),
                    Color.FromArgb(0, flashCol.R, flashCol.G, flashCol.B));
                dc.DrawEllipse(flashBrush, null, new Point(cx, cy), flashR * 1.35, flashR * 0.72);
            }

            // Phase 1->2: Dual expanding neon shockwave rings (r = 16 -> 135 over 0..460ms)
            if (ageMs <= 460.0)
            {
                double rt = ageMs / 460.0;
                double eased = 1.0 - Math.Pow(1.0 - rt, 2.4);
                double rOuter = 16.0 + (135.0 - 16.0) * eased;
                byte aOuter = (byte)(220 * (1.0 - rt));
                dc.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(aOuter, glowCol.R, glowCol.G, glowCol.B)), Math.Max(0.8, 5.5 * (1.0 - rt * 0.75))),
                    new Point(cx, cy), rOuter * 1.15, rOuter * 0.56);

                if (rt > 0.08)
                {
                    double rt2 = Math.Clamp((rt - 0.08) / 0.92, 0.0, 1.0);
                    double rInner = 10.0 + (98.0 - 10.0) * (1.0 - Math.Pow(1.0 - rt2, 2.2));
                    byte aInner = (byte)(190 * (1.0 - rt2));
                    dc.DrawEllipse(null,
                        new Pen(new SolidColorBrush(Color.FromArgb(aInner, 255, 255, 255)), Math.Max(0.6, 3.0 * (1.0 - rt2 * 0.8))),
                        new Point(cx, cy), rInner * 1.1, rInner * 0.52);
                }
            }

            // Phase 2: 14 vector 4-point sparkle stars (✦) & diamonds flying radially outward
            if (ageMs <= 780.0)
            {
                double pt = Math.Clamp(ageMs / 780.0, 0.0, 1.0);
                double drag = 1.0 - Math.Pow(1.0 - pt, 2.5);
                double pAlpha = pt < 0.15 ? pt / 0.15 : Math.Clamp(1.0 - (pt - 0.15) / 0.85, 0.0, 1.0);

                for (int i = 0; i < BurstParticles.Length; i++)
                {
                    var seed = BurstParticles[i];
                    double dist = seed.Speed * drag * 1.25;
                    double px = cx + Math.Cos(seed.AngleRad) * dist * 1.35;
                    double py = cy + Math.Sin(seed.AngleRad) * dist * 0.65;
                    double pSize = seed.Size * (1.0 - pt * 0.45);
                    if (pSize < 1.2) continue;

                    Color pCol = ShiftColorTint(midCol, glowCol, seed.HueOffset);
                    byte a = (byte)Math.Clamp(255 * pAlpha, 0, 255);
                    var fill = new SolidColorBrush(Color.FromArgb(a, pCol.R, pCol.G, pCol.B));
                    var stroke = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 0.85), 255, 255, 255)), 0.9);
                    double spinAngle = seed.AngleRad + seed.SpinSpeed * pt;

                    if (seed.IsDiamond)
                        DrawDiamond(dc, new Point(px, py), pSize, spinAngle, fill, stroke);
                    else
                        DrawSparkleStar(dc, new Point(px, py), pSize, spinAngle, fill, stroke);
                }
            }

            // Callout typography (46pt Heavy Italic, -6° arcade tilt)
            dc.PushOpacity(opacity);

            var calloutFt = new FormattedText(_activeBurstTag, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                CalloutTypeface, 46.0, Brushes.White, dpi);
            var geo = calloutFt.BuildGeometry(new Point(0, 0));
            var bounds = geo.Bounds;

            dc.PushTransform(new TranslateTransform(cx, cy + yOffset));
            dc.PushTransform(new RotateTransform(-6.0));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(
                -(bounds.X + bounds.Width * 0.5),
                -(bounds.Y + bounds.Height * 0.5)));

            // Layer 1: 3D block extrusion (+5, +6, #E0080512, 6px stroke)
            dc.PushTransform(new TranslateTransform(5.0, 6.0));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(224, 8, 5, 18)),
                new Pen(new SolidColorBrush(Color.FromArgb(224, 8, 5, 18)), 6.0) { LineJoin = PenLineJoin.Round }, geo);
            dc.Pop();

            // Layer 2: Wide Neon Glow (12px soft pen)
            dc.DrawGeometry(null,
                new Pen(new SolidColorBrush(Color.FromArgb(145, glowCol.R, glowCol.G, glowCol.B)), 12.0) { LineJoin = PenLineJoin.Round }, geo);

            // Layer 3: Crisp Arcade Outline (5px #FF120A22)
            dc.DrawGeometry(null,
                new Pen(new SolidColorBrush(Color.FromArgb(255, 18, 10, 34)), 5.0) { LineJoin = PenLineJoin.Round }, geo);

            // Layer 4: Metallic 3-stop vertical gradient fill + white specular highlight
            var fillGrad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(topCol, 0.0),
                    new GradientStop(midCol, 0.50),
                    new GradientStop(botCol, 1.0)
                }
            };
            dc.DrawGeometry(fillGrad, null, geo);

            var specGrad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 0.48),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(135, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                }
            };
            dc.DrawGeometry(specGrad, null, geo);

            dc.Pop(); // center
            dc.Pop(); // scale
            dc.Pop(); // rotate
            dc.Pop(); // translate

            // Combo badge when combo >= 3 (breaking out at cy + 46!)
            if (_activeBurstCombo >= 3)
            {
                string comboText = $"🔥 {_activeBurstCombo} COMBO!";
                var comboFt = new FormattedText(comboText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    ComboTypeface, 24.0, Brushes.White, dpi);
                var comboGeo = comboFt.BuildGeometry(new Point(0, 0));
                var cb = comboGeo.Bounds;
                double comboScale = Math.Min(1.18, 0.90 + (scale - 0.85) * 0.35);

                dc.PushTransform(new TranslateTransform(cx, cy + 46.0 + yOffset * 0.7));
                dc.PushTransform(new RotateTransform(-4.0));
                dc.PushTransform(new ScaleTransform(comboScale, comboScale));
                dc.PushTransform(new TranslateTransform(
                    -(cb.X + cb.Width * 0.5),
                    -(cb.Y + cb.Height * 0.5)));

                // Extrusion
                dc.PushTransform(new TranslateTransform(3.0, 3.5));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(220, 8, 5, 18)),
                    new Pen(new SolidColorBrush(Color.FromArgb(220, 8, 5, 18)), 4.0) { LineJoin = PenLineJoin.Round }, comboGeo);
                dc.Pop();

                // Glow
                dc.DrawGeometry(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(135, 255, 110, 0)), 8.0) { LineJoin = PenLineJoin.Round }, comboGeo);

                // Outline
                dc.DrawGeometry(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(255, 20, 8, 28)), 3.6) { LineJoin = PenLineJoin.Round }, comboGeo);

                // Fill
                var comboGrad = new LinearGradientBrush(
                    Color.FromArgb(255, 255, 250, 210),
                    Color.FromArgb(255, 255, 120, 20),
                    90.0);
                dc.DrawGeometry(comboGrad, null, comboGeo);

                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }

            dc.Pop(); // opacity
        }

        private static Color ShiftColorTint(Color primary, Color secondary, double hueOffset)
        {
            double mix = Math.Clamp((hueOffset + 15.0) / 30.0, 0.0, 1.0);
            if (mix > 0.85) return Color.FromArgb(255, 255, 255, 255);
            byte r = (byte)Math.Clamp(primary.R + (secondary.R - primary.R) * mix, 0, 255);
            byte g = (byte)Math.Clamp(primary.G + (secondary.G - primary.G) * mix, 0, 255);
            byte b = (byte)Math.Clamp(primary.B + (secondary.B - primary.B) * mix, 0, 255);
            return Color.FromArgb(255, r, g, b);
        }

        private static void DrawSparkleStar(DrawingContext dc, Point center, double outerR, double angleRad, Brush fill, Pen stroke)
        {
            double innerR = outerR * 0.30;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                for (int i = 0; i < 8; i++)
                {
                    double r = (i % 2 == 0) ? outerR : innerR;
                    double a = angleRad + i * Math.PI * 0.25;
                    var pt = new Point(center.X + Math.Cos(a) * r, center.Y + Math.Sin(a) * r);
                    if (i == 0) ctx.BeginFigure(pt, true, true);
                    else ctx.LineTo(pt, true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(fill, stroke, geo);
        }

        private static void DrawDiamond(DrawingContext dc, Point center, double radius, double angleRad, Brush fill, Pen stroke)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                for (int i = 0; i < 4; i++)
                {
                    double r = (i % 2 == 0) ? radius * 1.15 : radius * 0.62;
                    double a = angleRad + i * Math.PI * 0.5;
                    var pt = new Point(center.X + Math.Cos(a) * r, center.Y + Math.Sin(a) * r);
                    if (i == 0) ctx.BeginFigure(pt, true, true);
                    else ctx.LineTo(pt, true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(fill, stroke, geo);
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

        private double MidiToY(double midi, double midiRange)
        {
            double norm = Math.Clamp((midi - _minMidi) / midiRange, 0.0, 1.0);
            const double innerTop = RibbonTop + 8.0;       // 26
            const double innerHeight = RibbonHeight - 16.0; // 122
            return innerTop + (1.0 - norm) * innerHeight;
        }
    }

    /// <summary>
    /// 音準導引帶疊加控制器：
    /// 使用固定 slot="pitch-guide" 原地更新 OSD 點陣圖（零閃爍），支援 ~22 FPS 平滑動畫。
    /// </summary>
    public sealed class PitchGuideOverlay : IDisposable
    {
        private const string OverlaySlot = "pitch-guide";
        private const int MinOverlayRefreshMs = 42; // ~24 FPS ceiling for mpv OSD compositing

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

        public bool IsPreviewActive => _ribbon.IsPreviewActive(Environment.TickCount64);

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
                    PushOsdFrame(now);
                }
            }
        }

        public void AnimateTick(double interpolatedTimeMs)
        {
            if (!_isEnabled) return;

            long now = Environment.TickCount64;
            bool wasPreview = _ribbon.IsPreviewActive(now);
            bool needsAnim = _ribbon.IsBurstActive(now) || _ribbon.IsScorePopActive(now) || wasPreview;

            _ribbon.UpdateAnimationTime(interpolatedTimeMs);

            if (!_tvOverlay.IsComposited) return;

            bool previewJustEnded = wasPreview && !_ribbon.IsPreviewActive(now);
            if (previewJustEnded || (needsAnim && now - _lastOverlayTickMs >= MinOverlayRefreshMs) || now - _lastOverlayTickMs >= MinOverlayRefreshMs)
            {
                PushOsdFrame(now);
            }
        }

        public void TriggerPreviewBurst(double demoScore = 92.0, string tag = "PERFECT!!", int combo = 18)
        {
            if (!_isEnabled)
            {
                IsEnabled = true;
            }

            _ribbon.TriggerPreviewBurst(demoScore, tag, combo);

            if (_tvOverlay.IsComposited)
            {
                PushOsdFrame(Environment.TickCount64);
            }
        }

        private void PushOsdFrame(long now)
        {
            _lastOverlayTickMs = now;
            var parent = _ribbon.Parent as FrameworkElement;
            double parentW = parent?.ActualWidth ?? 0;
            double screenW = SystemParameters.PrimaryScreenWidth;
            double baseW = Math.Max(parentW, screenW);
            double w = baseW > 200 ? Math.Max(400.0, baseW - 48.0) : 1480.0;
            double h = _ribbon.Height > 0 ? _ribbon.Height : 250.0;
            var detached = _ribbon.CreateDetachedSnapshot(w, h);
            var anchor = parent ?? (FrameworkElement)_ribbon;
            // Fixed slot replaces in-place without flickering — do NOT remove previous item on every frame!
            _activeItem = _tvOverlay.ShowDetached(detached, w, anchor, new Vector(24, 80), OverlaySlot);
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

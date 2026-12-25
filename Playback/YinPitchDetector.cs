using System;
using System.Collections.Generic;

namespace UltimateKtv.Playback
{
    /// <summary>單一音高偵測影格。</summary>
    public sealed record PitchFrame(double TimestampMs, double F0Hz, double Confidence);

    /// <summary>
    /// 純 C# YIN 音高偵測器 (de Cheveigné &amp; Kawahara, 2002)，
    /// 內建拋物線內插、中位數濾波與類 Viterbi 八度跳躍抑制。
    /// </summary>
    public sealed class YinPitchDetector
    {
        public const int DefaultWindowSize = 2048;
        public const int DefaultHopSize = 1024; // ~23.2ms @ 44.1kHz (20-30ms hop)
        public const double DefaultMinF0Hz = 65.0;   // ~C2
        public const double DefaultMaxF0Hz = 1100.0; // ~C#6
        public const double DefaultThreshold = 0.15;
        public const float DefaultMinRms = 0.008f;

        private readonly int _windowSize;
        private readonly double _minF0Hz;
        private readonly double _maxF0Hz;
        private readonly double _threshold;
        private readonly float _minRms;

        // Reusable scratch buffers to minimize GC pressure in real-time use
        private readonly double[] _diffBuffer;
        private readonly double[] _cmndfBuffer;

        // Short history for real-time streaming median + octave-jump suppression
        private readonly double[] _recentF0 = new double[5];
        private int _recentCount;
        private double _lastVoicedF0;

        public YinPitchDetector(
            int windowSize = DefaultWindowSize,
            double minF0Hz = DefaultMinF0Hz,
            double maxF0Hz = DefaultMaxF0Hz,
            double threshold = DefaultThreshold,
            float minRms = DefaultMinRms)
        {
            if (windowSize < 64) throw new ArgumentOutOfRangeException(nameof(windowSize));
            if (minF0Hz <= 0 || maxF0Hz <= minF0Hz) throw new ArgumentOutOfRangeException(nameof(minF0Hz));

            _windowSize = windowSize;
            _minF0Hz = minF0Hz;
            _maxF0Hz = maxF0Hz;
            _threshold = threshold;
            _minRms = minRms;

            int half = windowSize / 2;
            _diffBuffer = new double[half + 1];
            _cmndfBuffer = new double[half + 1];
        }

        public int WindowSize => _windowSize;

        /// <summary>重置即時串流平滑狀態（切歌時呼叫）。</summary>
        public void Reset()
        {
            Array.Clear(_recentF0, 0, _recentF0.Length);
            _recentCount = 0;
            _lastVoicedF0 = 0;
        }

        /// <summary>
        /// 對單一音訊視窗執行 YIN 偵測，回傳 (F0Hz, Confidence)。
        /// 若為靜音或無聲段，回傳 (0, 0)。
        /// </summary>
        public (double F0Hz, double Confidence) DetectPitch(ReadOnlySpan<float> frame, int sampleRate)
        {
            if (sampleRate <= 0 || frame.Length < 64)
                return (0.0, 0.0);

            int len = Math.Min(frame.Length, _windowSize);
            int half = len / 2;

            // 1. RMS energy gate
            double sumSq = 0.0;
            for (int i = 0; i < len; i++)
            {
                double s = frame[i];
                sumSq += s * s;
            }
            double rms = Math.Sqrt(sumSq / len);
            if (rms < _minRms)
                return (0.0, 0.0);

            int tauMin = Math.Max(2, (int)Math.Floor(sampleRate / _maxF0Hz));
            int tauMax = Math.Min(half - 1, (int)Math.Ceiling(sampleRate / _minF0Hz));
            if (tauMax <= tauMin)
                return (0.0, 0.0);

            // 2. Difference function d(tau)
            double[] diff = tauMax < _diffBuffer.Length ? _diffBuffer : new double[tauMax + 1];
            double[] cmndf = tauMax < _cmndfBuffer.Length ? _cmndfBuffer : new double[tauMax + 1];

            diff[0] = 0.0;
            cmndf[0] = 1.0;
            double runningSum = 0.0;

            for (int tau = 1; tau <= tauMax; tau++)
            {
                double d = 0.0;
                for (int j = 0; j < half; j++)
                {
                    double delta = frame[j] - frame[j + tau];
                    d += delta * delta;
                }
                diff[tau] = d;
                runningSum += d;
                cmndf[tau] = runningSum > 1e-12 ? d * tau / runningSum : 1.0;
            }

            // 3. Absolute threshold search (first dip below threshold)
            int bestTau = -1;
            for (int tau = tauMin; tau <= tauMax; tau++)
            {
                if (cmndf[tau] < _threshold)
                {
                    while (tau + 1 <= tauMax && cmndf[tau + 1] < cmndf[tau])
                        tau++;
                    bestTau = tau;
                    break;
                }
            }

            // Fallback to global minimum if reasonably periodic
            if (bestTau < 0)
            {
                double minVal = double.MaxValue;
                for (int tau = tauMin; tau <= tauMax; tau++)
                {
                    if (cmndf[tau] < minVal)
                    {
                        minVal = cmndf[tau];
                        bestTau = tau;
                    }
                }
                if (bestTau < 0 || minVal > 0.35)
                    return (0.0, 0.0);
            }

            // 4. Parabolic interpolation for sub-sample accuracy
            double betterTau = bestTau;
            if (bestTau > tauMin && bestTau < tauMax)
            {
                double s0 = cmndf[bestTau - 1];
                double s1 = cmndf[bestTau];
                double s2 = cmndf[bestTau + 1];
                double denom = 2.0 * (2.0 * s1 - s2 - s0);
                if (Math.Abs(denom) > 1e-12)
                {
                    double shift = (s2 - s0) / denom;
                    if (Math.Abs(shift) <= 1.0)
                        betterTau = bestTau + shift;
                }
            }

            double f0 = sampleRate / betterTau;
            if (f0 < _minF0Hz || f0 > _maxF0Hz)
                return (0.0, 0.0);

            double confidence = Math.Clamp(1.0 - cmndf[bestTau], 0.0, 1.0);
            return (f0, confidence);
        }

        /// <summary>
        /// 即時串流偵測：執行 YIN 並套用八度跳躍抑制與中位數平滑。
        /// </summary>
        public PitchFrame DetectRealtimeFrame(ReadOnlySpan<float> frame, int sampleRate, double timestampMs)
        {
            var (rawF0, conf) = DetectPitch(frame, sampleRate);
            if (rawF0 <= 0.0)
            {
                return new PitchFrame(timestampMs, 0.0, 0.0);
            }

            double f0 = SuppressOctaveJump(rawF0, _lastVoicedF0, _minF0Hz, _maxF0Hz);

            // Push into circular 5-frame median window
            int idx = _recentCount % _recentF0.Length;
            _recentF0[idx] = f0;
            _recentCount++;

            double smoothed = ComputeMedian(_recentF0, Math.Min(_recentCount, _recentF0.Length));
            _lastVoicedF0 = smoothed;
            return new PitchFrame(timestampMs, smoothed, conf);
        }

        /// <summary>
        /// 離線整段音高萃取：以固定 hop 切窗執行 YIN，再套用中位數濾波與 Viterbi 八度平滑。
        /// </summary>
        public List<PitchFrame> ExtractTrack(
            ReadOnlySpan<float> monoSamples,
            int sampleRate,
            int hopSize = DefaultHopSize)
        {
            if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));

            var rawFrames = new List<PitchFrame>();
            if (monoSamples.Length < _windowSize || sampleRate <= 0)
                return rawFrames;

            for (int pos = 0; pos + _windowSize <= monoSamples.Length; pos += hopSize)
            {
                double tsMs = pos * 1000.0 / sampleRate;
                var (f0, conf) = DetectPitch(monoSamples.Slice(pos, _windowSize), sampleRate);
                rawFrames.Add(new PitchFrame(tsMs, f0, conf));
            }

            return SmoothTrack(rawFrames, _minF0Hz, _maxF0Hz);
        }

        /// <summary>
        /// 對整條音高軌跡套用 Viterbi 八度連續性最佳化 + 3-frame 中位數濾波。
        /// </summary>
        public static List<PitchFrame> SmoothTrack(
            IReadOnlyList<PitchFrame> frames,
            double minF0Hz = DefaultMinF0Hz,
            double maxF0Hz = DefaultMaxF0Hz)
        {
            int n = frames.Count;
            if (n == 0) return new List<PitchFrame>();

            // Step 1: Viterbi octave-error suppression across voiced frames
            // 3 states per frame: 0 = f0/2, 1 = f0 (original), 2 = f0*2
            double[] viterbiF0 = new double[n];
            double[] prevCost = { 0.0, 0.0, 0.0 };
            int[,] backPtr = new int[n, 3];
            double[,] candF0 = new double[n, 3];
            bool hasPrevVoiced = false;

            const double octavePenalty = 2.5; // prefer original YIN candidate unless jump is large

            for (int i = 0; i < n; i++)
            {
                double f = frames[i].F0Hz;
                if (f <= 0.0)
                {
                    viterbiF0[i] = 0.0;
                    hasPrevVoiced = false;
                    prevCost[0] = prevCost[1] = prevCost[2] = 0.0;
                    continue;
                }

                candF0[i, 0] = f * 0.5;
                candF0[i, 1] = f;
                candF0[i, 2] = f * 2.0;

                double[] curCost = new double[3];
                for (int s = 0; s < 3; s++)
                {
                    double c = candF0[i, s];
                    double emit = (c < minF0Hz || c > maxF0Hz) ? 1e6 : (s == 1 ? 0.0 : octavePenalty);

                    if (!hasPrevVoiced)
                    {
                        curCost[s] = emit;
                        backPtr[i, s] = 1;
                    }
                    else
                    {
                        double best = double.MaxValue;
                        int bestPrev = 1;
                        for (int p = 0; p < 3; p++)
                        {
                            double pf = candF0[i - 1, p];
                            double trans = pf > 0.0 && c > 0.0 ? Math.Abs(SemitoneDiff(c, pf)) : 0.0;
                            double total = prevCost[p] + trans + emit;
                            if (total < best)
                            {
                                best = total;
                                bestPrev = p;
                            }
                        }
                        curCost[s] = best;
                        backPtr[i, s] = bestPrev;
                    }
                }

                prevCost = curCost;
                hasPrevVoiced = true;

                // If next frame is unvoiced or end of track, backtrack this voiced segment
                bool endOfSegment = (i == n - 1) || frames[i + 1].F0Hz <= 0.0;
                if (endOfSegment)
                {
                    int bestState = 1;
                    double minC = prevCost[1];
                    if (prevCost[0] < minC) { minC = prevCost[0]; bestState = 0; }
                    if (prevCost[2] < minC) { bestState = 2; }

                    int k = i;
                    int state = bestState;
                    while (k >= 0 && frames[k].F0Hz > 0.0)
                    {
                        viterbiF0[k] = candF0[k, state];
                        state = backPtr[k, state];
                        k--;
                    }
                }
            }

            // Step 2: 3-frame median filter on voiced frames to remove isolated spikes
            var result = new List<PitchFrame>(n);
            double[] win = new double[3];
            for (int i = 0; i < n; i++)
            {
                if (viterbiF0[i] <= 0.0)
                {
                    result.Add(frames[i]);
                    continue;
                }

                int count = 0;
                for (int d = -1; d <= 1; d++)
                {
                    int idx = i + d;
                    if (idx >= 0 && idx < n && viterbiF0[idx] > 0.0)
                        win[count++] = viterbiF0[idx];
                }

                double med = ComputeMedian(win, count);
                result.Add(new PitchFrame(frames[i].TimestampMs, med, frames[i].Confidence));
            }

            return result;
        }

        private static double SuppressOctaveJump(double rawF0, double lastVoicedF0, double minF0, double maxF0)
        {
            if (lastVoicedF0 <= 0.0) return rawF0;

            double diffOrig = Math.Abs(SemitoneDiff(rawF0, lastVoicedF0));
            if (diffOrig < 9.0) return rawF0;

            double best = rawF0;
            double bestDiff = diffOrig;

            double half = rawF0 * 0.5;
            if (half >= minF0)
            {
                double d = Math.Abs(SemitoneDiff(half, lastVoicedF0));
                if (d < bestDiff - 3.0) { best = half; bestDiff = d; }
            }

            double dbl = rawF0 * 2.0;
            if (dbl <= maxF0)
            {
                double d = Math.Abs(SemitoneDiff(dbl, lastVoicedF0));
                if (d < bestDiff - 3.0) { best = dbl; }
            }

            return best;
        }

        private static double ComputeMedian(double[] values, int count)
        {
            if (count <= 0) return 0.0;
            if (count == 1) return values[0];

            Span<double> tmp = stackalloc double[count];
            for (int i = 0; i < count; i++) tmp[i] = values[i];
            tmp.Sort();
            return (count & 1) == 1 ? tmp[count / 2] : 0.5 * (tmp[count / 2 - 1] + tmp[count / 2]);
        }

        public static double HzToMidi(double hz) => hz > 0.0 ? 69.0 + 12.0 * Math.Log2(hz / 440.0) : 0.0;

        public static double MidiToHz(double midi) => 440.0 * Math.Pow(2.0, (midi - 69.0) / 12.0);

        public static double SemitoneDiff(double hzA, double hzB)
            => (hzA > 0.0 && hzB > 0.0) ? 12.0 * Math.Log2(hzA / hzB) : 0.0;
    }
}

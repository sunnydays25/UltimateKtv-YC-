using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace UltimateKtv.AiSidecar.Services;

/// <summary>離線 .pitch 檔案的單一影格 DTO（精簡欄位以縮小檔案體積）。</summary>
public sealed class PitchFileFrame
{
    [JsonProperty("t")]
    public double TimestampMs { get; set; }

    [JsonProperty("f")]
    public double F0Hz { get; set; }

    [JsonProperty("c")]
    public double Confidence { get; set; }
}

/// <summary>離線 .pitch 檔案根結構。</summary>
public sealed class PitchTrackFile
{
    [JsonProperty("version")]
    public int Version { get; set; } = 1;

    [JsonProperty("sampleRate")]
    public int SampleRate { get; set; } = 44100;

    [JsonProperty("hopMs")]
    public double HopMs { get; set; } = 23.22;

    [JsonProperty("frames")]
    public List<PitchFileFrame> Frames { get; set; } = new();
}

/// <summary>
/// 離線參考音高萃取器：
/// 使用與主程式 <c>YinPitchDetector</c> 相同的純 C# YIN + Viterbi/中位數平滑演算法，
/// 從人聲軌（或原始音訊）萃取參考音高並輸出 <c>&lt;song&gt;.pitch</c> 精簡 JSON。
/// </summary>
public sealed class PitchExtractor
{
    public const int TargetSampleRate = 44100;
    public const int DefaultWindowSize = 2048;
    public const int DefaultHopSize = 1024; // ~23.22ms @ 44.1kHz
    public const double DefaultMinF0Hz = 65.0;
    public const double DefaultMaxF0Hz = 1100.0;
    public const double DefaultThreshold = 0.15;
    public const float DefaultMinRms = 0.008f;

    private readonly string _ffmpegPath;

    public PitchExtractor(string ffmpegPath)
    {
        _ffmpegPath = ffmpegPath;
    }

    /// <summary>
    /// 從音訊或影片檔案（建議傳入人聲軌 WAV）萃取參考音高並寫入 <paramref name="outputPitchPath"/>。
    /// 失敗時回傳 null，不中斷 Sidecar 管線。
    /// </summary>
    public async Task<string?> ExtractToPitchFileAsync(
        string audioOrVideoPath,
        string outputPitchPath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(audioOrVideoPath) || !File.Exists(audioOrVideoPath))
            return null;

        string tempWav = Path.Combine(Path.GetTempPath(), $"uktv_pitch_{Guid.NewGuid():N}.wav");
        try
        {
            bool decoded = await DecodeTo44kMonoWavAsync(audioOrVideoPath, tempWav, ct);
            if (!decoded || !File.Exists(tempWav))
                return null;

            float[] samples = ReadPcm16MonoWav(tempWav, out int sampleRate);
            if (samples.Length < DefaultWindowSize || sampleRate <= 0)
                return null;

            var track = ExtractFromSamples(samples, sampleRate, DefaultWindowSize, DefaultHopSize);

            string? dir = Path.GetDirectoryName(outputPitchPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string json = JsonConvert.SerializeObject(track, Formatting.None);
            await File.WriteAllTextAsync(outputPitchPath, json, ct);
            return outputPitchPath;
        }
        catch
        {
            return null;
        }
        finally
        {
            try { if (File.Exists(tempWav)) File.Delete(tempWav); } catch { }
        }
    }

    /// <summary>對單聲道浮點取樣陣列執行 YIN + Viterbi + 中位數平滑，回傳精簡音高軌跡。</summary>
    public static PitchTrackFile ExtractFromSamples(
        ReadOnlySpan<float> monoSamples,
        int sampleRate,
        int windowSize = DefaultWindowSize,
        int hopSize = DefaultHopSize)
    {
        var track = new PitchTrackFile
        {
            Version = 1,
            SampleRate = sampleRate,
            HopMs = Math.Round(hopSize * 1000.0 / sampleRate, 2)
        };

        if (monoSamples.Length < windowSize || sampleRate <= 0 || hopSize <= 0)
            return track;

        int half = windowSize / 2;
        double[] diff = new double[half + 1];
        double[] cmndf = new double[half + 1];

        var raw = new List<(double TsMs, double F0, double Conf)>();
        for (int pos = 0; pos + windowSize <= monoSamples.Length; pos += hopSize)
        {
            double tsMs = pos * 1000.0 / sampleRate;
            var (f0, conf) = DetectYinFrame(monoSamples.Slice(pos, windowSize), sampleRate, diff, cmndf);
            raw.Add((tsMs, f0, conf));
        }

        // Viterbi octave-error suppression + 3-frame median filter
        var smoothed = SmoothTrack(raw);

        // Emit compact frames (omit unvoiced silence runs to keep .pitch small)
        foreach (var item in smoothed)
        {
            if (item.F0 <= 0.0) continue;
            track.Frames.Add(new PitchFileFrame
            {
                TimestampMs = Math.Round(item.TsMs, 1),
                F0Hz = Math.Round(item.F0, 2),
                Confidence = Math.Round(item.Conf, 3)
            });
        }

        return track;
    }

    private static (double F0Hz, double Confidence) DetectYinFrame(
        ReadOnlySpan<float> frame,
        int sampleRate,
        double[] diff,
        double[] cmndf)
    {
        int len = frame.Length;
        int half = len / 2;

        double sumSq = 0.0;
        for (int i = 0; i < len; i++)
        {
            double s = frame[i];
            sumSq += s * s;
        }
        if (Math.Sqrt(sumSq / len) < DefaultMinRms)
            return (0.0, 0.0);

        int tauMin = Math.Max(2, (int)Math.Floor(sampleRate / DefaultMaxF0Hz));
        int tauMax = Math.Min(half - 1, (int)Math.Ceiling(sampleRate / DefaultMinF0Hz));
        if (tauMax <= tauMin)
            return (0.0, 0.0);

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

        int bestTau = -1;
        for (int tau = tauMin; tau <= tauMax; tau++)
        {
            if (cmndf[tau] < DefaultThreshold)
            {
                while (tau + 1 <= tauMax && cmndf[tau + 1] < cmndf[tau])
                    tau++;
                bestTau = tau;
                break;
            }
        }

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
        if (f0 < DefaultMinF0Hz || f0 > DefaultMaxF0Hz)
            return (0.0, 0.0);

        return (f0, Math.Clamp(1.0 - cmndf[bestTau], 0.0, 1.0));
    }

    private static List<(double TsMs, double F0, double Conf)> SmoothTrack(
        List<(double TsMs, double F0, double Conf)> frames)
    {
        int n = frames.Count;
        if (n == 0) return frames;

        double[] viterbiF0 = new double[n];
        double[] prevCost = { 0.0, 0.0, 0.0 };
        int[,] backPtr = new int[n, 3];
        double[,] candF0 = new double[n, 3];
        bool hasPrevVoiced = false;
        const double octavePenalty = 2.5;

        for (int i = 0; i < n; i++)
        {
            double f = frames[i].F0;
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
                double emit = (c < DefaultMinF0Hz || c > DefaultMaxF0Hz) ? 1e6 : (s == 1 ? 0.0 : octavePenalty);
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
                        double trans = pf > 0.0 && c > 0.0 ? Math.Abs(12.0 * Math.Log2(c / pf)) : 0.0;
                        double total = prevCost[p] + trans + emit;
                        if (total < best) { best = total; bestPrev = p; }
                    }
                    curCost[s] = best;
                    backPtr[i, s] = bestPrev;
                }
            }

            prevCost = curCost;
            hasPrevVoiced = true;

            if (i == n - 1 || frames[i + 1].F0 <= 0.0)
            {
                int bestState = 1;
                double minC = prevCost[1];
                if (prevCost[0] < minC) { minC = prevCost[0]; bestState = 0; }
                if (prevCost[2] < minC) { bestState = 2; }

                int k = i;
                int state = bestState;
                while (k >= 0 && frames[k].F0 > 0.0)
                {
                    viterbiF0[k] = candF0[k, state];
                    state = backPtr[k, state];
                    k--;
                }
            }
        }

        var result = new List<(double TsMs, double F0, double Conf)>(n);
        Span<double> win = stackalloc double[3];
        for (int i = 0; i < n; i++)
        {
            if (viterbiF0[i] <= 0.0)
            {
                result.Add(frames[i]);
                continue;
            }
            int cnt = 0;
            for (int d = -1; d <= 1; d++)
            {
                int idx = i + d;
                if (idx >= 0 && idx < n && viterbiF0[idx] > 0.0)
                    win[cnt++] = viterbiF0[idx];
            }
            Span<double> slice = win.Slice(0, cnt);
            slice.Sort();
            double med = (cnt & 1) == 1 ? slice[cnt / 2] : 0.5 * (slice[cnt / 2 - 1] + slice[cnt / 2]);
            result.Add((frames[i].TsMs, med, frames[i].Conf));
        }

        return result;
    }

    private async Task<bool> DecodeTo44kMonoWavAsync(string inputPath, string outputWavPath, CancellationToken ct)
    {
        if (!File.Exists(_ffmpegPath)) return false;

        var psi = new ProcessStartInfo
        {
            FileName = _ffmpegPath,
            Arguments = $"-nostdin -loglevel error -y -i \"{inputPath}\" -vn -ac 1 -ar {TargetSampleRate} -f wav -acodec pcm_s16le \"{outputWavPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        using var proc = Process.Start(psi);
        if (proc == null) return false;
        var drainOut = proc.StandardOutput.ReadToEndAsync(ct);
        var drainErr = proc.StandardError.ReadToEndAsync(ct);
        await Task.WhenAll(drainOut, drainErr, proc.WaitForExitAsync(ct));
        return proc.ExitCode == 0;
    }

    private static float[] ReadPcm16MonoWav(string wavPath, out int sampleRate)
    {
        sampleRate = TargetSampleRate;
        using var fs = File.OpenRead(wavPath);
        using var br = new BinaryReader(fs);

        if (fs.Length < 44) return Array.Empty<float>();

        // Skip RIFF header (12 bytes) and scan chunks for "fmt " and "data"
        fs.Position = 12;
        int dataSize = 0;
        long dataOffset = -1;

        while (fs.Position + 8 <= fs.Length)
        {
            string chunkId = new string(br.ReadChars(4));
            int chunkSize = br.ReadInt32();
            if (chunkId == "fmt " && chunkSize >= 16)
            {
                long fmtStart = fs.Position;
                br.ReadInt16(); // audioFormat
                br.ReadInt16(); // numChannels
                sampleRate = br.ReadInt32();
                fs.Position = fmtStart + chunkSize;
            }
            else if (chunkId == "data")
            {
                dataOffset = fs.Position;
                dataSize = Math.Min(chunkSize, (int)(fs.Length - fs.Position));
                break;
            }
            else
            {
                fs.Position += chunkSize;
            }
        }

        if (dataOffset < 0 || dataSize <= 0) return Array.Empty<float>();

        fs.Position = dataOffset;
        int sampleCount = dataSize / 2;
        var samples = new float[sampleCount];
        byte[] raw = br.ReadBytes(sampleCount * 2);
        for (int i = 0; i < sampleCount; i++)
        {
            short s = BitConverter.ToInt16(raw, i * 2);
            samples[i] = s / 32768f;
        }
        return samples;
    }
}

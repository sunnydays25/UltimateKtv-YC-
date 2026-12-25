using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using UltimateKtv.AiSidecar.Models;

namespace UltimateKtv.AiSidecar.Services;

/// <summary>
/// 背景 AI 處理佇列工作器：
/// 負責依序處理新下載的 YouTube 歌曲或手動加入的舊歌，
/// 失敗不影響主程式，完成後於歌曲旁寫入 .ai.json 狀態紀錄。
/// </summary>
public sealed class AiPipelineWorker : IDisposable
{
    private readonly ConcurrentQueue<AiJobRequest> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly LrclibClient _lrclib = new();
    private readonly HardwareProfile _hardware;
    private readonly string _ffmpegPath;

    public AiPipelineWorker(string ffmpegPath, HardwareProfile? hardware = null)
    {
        _ffmpegPath = ffmpegPath;
        _hardware = hardware ?? DetectHardware();
    }

    public void Enqueue(AiJobRequest request)
    {
        _queue.Enqueue(request);
        _signal.Release();
    }

    public async Task RunAsync(Action<string> reportJsonEvent, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await _signal.WaitAsync(ct);
            if (!_queue.TryDequeue(out var job)) continue;

            try
            {
                reportJsonEvent(JsonConvert.SerializeObject(new { type = "started", videoPath = job.VideoPath, title = job.Title }));
                var meta = await ProcessJobAsync(job, ct);
                reportJsonEvent(JsonConvert.SerializeObject(new { type = "completed", videoPath = job.VideoPath, metadata = meta }));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                reportJsonEvent(JsonConvert.SerializeObject(new { type = "failed", videoPath = job.VideoPath, error = ex.Message }));
            }
        }
    }

    private async Task<AiMetadata> ProcessJobAsync(AiJobRequest job, CancellationToken ct)
    {
        var meta = new AiMetadata { ProcessedAtUtc = DateTime.UtcNow };
        string assPath = Path.ChangeExtension(job.VideoPath, ".ass");

        if (job.GenerateLyrics)
        {
            if (!job.ForceOverwriteAss && File.Exists(assPath))
            {
                meta.LyricsSource = "existing_ass";
                meta.LyricsVerified = true;
            }
            else
            {
                var lrc = await _lrclib.SearchAsync(job.Title, job.Artist, job.DurationSeconds, ct);
                // TODO (Phase 1 實測階段)：
                // 1. 呼叫 Extract16kMonoWavAsync(_ffmpegPath, job.VideoPath, tempWav, ct)
                // 2. 透過 Whisper.net 取得逐字 WordTimestamp
                // 3. 經 OpenCCNET (s2twp) 轉繁體後呼叫 LyricsAligner.AlignSyncedLrcWithWhisper
                if (lrc is { SyncedLines.Count: > 0 })
                {
                    int durationMs = (int)((job.DurationSeconds ?? 240) * 1000);
                    var traditionalLines = lrc.SyncedLines
                        .Select(x => new LrcLineEntry(x.TimeMs, ToTraditionalChinese(x.Text)))
                        .ToList();
                    var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(traditionalLines, Array.Empty<WordTimestamp>(), durationMs);
                    if (AssGenerator.WriteAssIfAllowed(job.VideoPath, job.Title, aligned, isVerified: true, job.ForceOverwriteAss, out _))
                    {
                        meta.LyricsSource = "lrclib_aligned";
                        meta.LyricsVerified = true;
                    }
                }
            }
        }

        string metaPath = Path.ChangeExtension(job.VideoPath, ".ai.json");
        await File.WriteAllTextAsync(metaPath, JsonConvert.SerializeObject(meta, Formatting.Indented), ct);
        return meta;
    }

    public static async Task Extract16kMonoWavAsync(string ffmpegPath, string inputMedia, string outputWav, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            Arguments = $"-y -i \"{inputMedia}\" -vn -ac 1 -ar 16000 -f wav \"{outputWav}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("無法啟動 ffmpeg。");
        await proc.WaitForExitAsync(ct);
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg 解碼失敗 (ExitCode={proc.ExitCode})。");
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(
        string lpLocaleName,
        uint dwMapFlags,
        string lpSrcStr,
        int cchSrc,
        char[]? lpDestStr,
        int cchDest,
        IntPtr lpVersionInformation,
        IntPtr lpReserved,
        IntPtr sortHandle);

    private static string ToTraditionalChinese(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        const uint LCMAP_TRADITIONAL_CHINESE = 0x04000000;
        int len = LCMapStringEx("zh-TW", LCMAP_TRADITIONAL_CHINESE, text, text.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (len <= 0) return text;
        var buffer = new char[len];
        int written = LCMapStringEx("zh-TW", LCMAP_TRADITIONAL_CHINESE, text, text.Length, buffer, len, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return written > 0 ? new string(buffer, 0, written) : text;
    }

    public static HardwareProfile DetectHardware()
    {
        // 後續於實測階段加入 DirectML / VRAM 偵測；目前預設保守 CPU 策略確保老電腦不爆記憶體
        return new HardwareProfile
        {
            UseGpu = false,
            ExecutionProvider = "CPU",
            RecommendedWhisperModel = "ggml-small-q5_1.bin",
            MaxCpuThreads = Math.Max(1, Environment.ProcessorCount / 2)
        };
    }

    public void Dispose()
    {
        _signal.Dispose();
        _lrclib.Dispose();
    }
}

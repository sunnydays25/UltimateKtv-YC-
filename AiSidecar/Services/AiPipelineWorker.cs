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
    private readonly ConcurrentQueue<(AiJobRequest Job, int DurationMs)> _whisperQueue = new();
    private readonly SemaphoreSlim _whisperSignal = new(0);
    private readonly LrclibClient _lrclib = new();
    private readonly WhisperTranscriber _whisper;
    private readonly VocalSeparator _vocalSeparator;
    private readonly PitchExtractor _pitchExtractor;
    private readonly HardwareProfile _hardware;
    private readonly string _ffmpegPath;

    public AiPipelineWorker(string ffmpegPath, HardwareProfile? hardware = null)
    {
        _ffmpegPath = ffmpegPath;
        _hardware = hardware ?? DetectHardware();
        _whisper = new WhisperTranscriber(_ffmpegPath, _hardware);
        _vocalSeparator = new VocalSeparator(_ffmpegPath, hardware: _hardware);
        _pitchExtractor = new PitchExtractor(_ffmpegPath);
    }

    public void Enqueue(AiJobRequest request)
    {
        _queue.Enqueue(request);
        _signal.Release();
    }

    public async Task RunAsync(Action<string> reportJsonEvent, CancellationToken ct)
    {
        // 背景慢速通道：專門執行 CPU Whisper 備援，絕不阻塞快速通道（LRCLIB 歌詞 + 音準分析）
        var whisperTask = RunWhisperWorkerAsync(reportJsonEvent, ct);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _signal.WaitAsync(ct);
                if (!_queue.TryDequeue(out var job)) continue;

                try
                {
                    reportJsonEvent(JsonConvert.SerializeObject(new { type = "started", videoPath = job.VideoPath, title = job.Title }));
                    await ProcessJobAsync(job, reportJsonEvent, ct);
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
        finally
        {
            try { await whisperTask; } catch (OperationCanceledException) { }
        }
    }

    private async Task RunWhisperWorkerAsync(Action<string> reportJsonEvent, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await _whisperSignal.WaitAsync(ct);
            if (!_whisperQueue.TryDequeue(out var item)) continue;

            var (job, durationMs) = item;
            string assPath = Path.ChangeExtension(job.VideoPath, ".ass");
            if (!job.ForceOverwriteAss && File.Exists(assPath)) continue;

            try
            {
                var whisperResult = await _whisper.TranscribeAsync(job.VideoPath, ct);
                if (whisperResult is { Segments.Count: > 0 })
                {
                    var traditionalSegments = whisperResult.Segments
                        .Select(x => new LrcLineEntry(x.TimeMs, ToTraditionalChinese(x.Text)))
                        .ToList();
                    var traditionalWords = whisperResult.Words
                        .Select(w => new WordTimestamp(ToTraditionalChinese(w.Text), w.StartMs, w.EndMs))
                        .ToList();
                    var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(traditionalSegments, traditionalWords, durationMs);
                    if (AssGenerator.WriteAssIfAllowed(job.VideoPath, job.Title, aligned, isVerified: false, job.ForceOverwriteAss, out _))
                    {
                        string metaPath = Path.ChangeExtension(job.VideoPath, ".ai.json");
                        string pitchPath = Path.ChangeExtension(job.VideoPath, ".pitch");
                        string instPath = VocalSeparator.GetAccompanimentPath(job.VideoPath);
                        var duetInfo = AssGenerator.ExtractDuetInfo(aligned);
                        var meta = new AiMetadata
                        {
                            ProcessedAtUtc = DateTime.UtcNow,
                            LyricsSource = "whisper_only",
                            LyricsVerified = false,
                            WhisperModel = whisperResult.ModelName,
                            AccompanimentFile = File.Exists(instPath) ? Path.GetFileName(instPath) : null,
                            PitchFile = File.Exists(pitchPath) ? Path.GetFileName(pitchPath) : null,
                            DuetSegments = duetInfo.Segments.Count > 0 ? duetInfo.Segments : null,
                            DuetRoleALabel = duetInfo.Segments.Count > 0 ? duetInfo.RoleALabel : null,
                            DuetRoleBLabel = duetInfo.Segments.Count > 0 ? duetInfo.RoleBLabel : null
                        };
                        await File.WriteAllTextAsync(metaPath, JsonConvert.SerializeObject(meta, Formatting.Indented), ct);
                        reportJsonEvent(JsonConvert.SerializeObject(new
                        {
                            type = "completed",
                            videoPath = job.VideoPath,
                            assPath = assPath,
                            lyricsGenerated = true
                        }));
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[AiPipelineWorker] Whisper background fallback failed for '{job.Title}': {ex.Message}");
            }
        }
    }

    private async Task<AiMetadata> ProcessJobAsync(AiJobRequest job, Action<string> reportJsonEvent, CancellationToken ct)
    {
        var meta = new AiMetadata { ProcessedAtUtc = DateTime.UtcNow };
        string assPath = Path.ChangeExtension(job.VideoPath, ".ass");
        string pitchPath = Path.ChangeExtension(job.VideoPath, ".pitch");
        int durationMs = (int)((job.DurationSeconds ?? 240) * 1000);
        bool needsWhisperFallback = false;
        bool emittedAnyCompleted = false;

        // Step 1 (~1s): 優先查詢 LRCLIB 同步歌詞，有結果立即寫入 .ass 並回報，不等 Whisper
        if (job.GenerateLyrics)
        {
            // Priority 1: 既有 .ass 預設保護不覆蓋
            if (!job.ForceOverwriteAss && File.Exists(assPath))
            {
                meta.LyricsSource = "existing_ass";
                meta.LyricsVerified = true;
            }
            else
            {
                LrclibResult? lrc = null;
                try
                {
                    lrc = await _lrclib.SearchAsync(job.Title, job.Artist, job.DurationSeconds, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[AiPipelineWorker] LRCLIB lookup failed for '{job.Title}': {ex.Message}");
                }

                // Priority 2: LRCLIB 同步歌詞（轉繁體）均勻對齊，立即產出 .ass 並通知主程式熱載入
                if (lrc is { SyncedLines.Count: > 0 })
                {
                    var traditionalLines = lrc.SyncedLines
                        .Select(x => new LrcLineEntry(x.TimeMs, ToTraditionalChinese(x.Text)))
                        .ToList();
                    var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(traditionalLines, Array.Empty<WordTimestamp>(), durationMs);
                    if (AssGenerator.WriteAssIfAllowed(job.VideoPath, job.Title, aligned, isVerified: true, job.ForceOverwriteAss, out _))
                    {
                        meta.LyricsSource = "lrclib_aligned";
                        meta.LyricsVerified = true;
                        var duetInfo = AssGenerator.ExtractDuetInfo(aligned);
                        if (duetInfo.Segments.Count > 0)
                        {
                            meta.DuetSegments = duetInfo.Segments;
                            meta.DuetRoleALabel = duetInfo.RoleALabel;
                            meta.DuetRoleBLabel = duetInfo.RoleBLabel;
                        }
                        emittedAnyCompleted = true;
                        reportJsonEvent(JsonConvert.SerializeObject(new
                        {
                            type = "completed",
                            videoPath = job.VideoPath,
                            assPath = assPath,
                            lyricsGenerated = true
                        }));
                    }
                }
                else
                {
                    needsWhisperFallback = true;
                }
            }
        }

        // Step 1.5 (Optional Phase 2): 若啟用伴奏分離且 HT-Demucs ONNX 模型已就緒，執行人聲分離
        // 記憶體不足 (>= 1200MB) 或失敗時優雅降級，絕不崩潰或阻塞管線
        string? accompanimentPath = null;
        bool accompanimentGenerated = false;
        string? tempVocalWavPath = null;
        string htdemucsModelPath = Path.Combine(AppContext.BaseDirectory, "Models", VocalSeparator.DefaultModelFileName);

        if (job.GenerateAccompaniment && File.Exists(htdemucsModelPath))
        {
            try
            {
                var sep = await _vocalSeparator.SeparateAsync(job.VideoPath, forceOverwrite: false, ct);
                if (sep.Success && !string.IsNullOrWhiteSpace(sep.AccompanimentPath))
                {
                    accompanimentPath = sep.AccompanimentPath;
                    accompanimentGenerated = true;
                    meta.AccompanimentFile = Path.GetFileName(sep.AccompanimentPath);
                    meta.DemucsModel = sep.ModelName;
                    if (!string.IsNullOrWhiteSpace(sep.TempVocalWavPath) && File.Exists(sep.TempVocalWavPath))
                    {
                        tempVocalWavPath = sep.TempVocalWavPath;
                    }
                    emittedAnyCompleted = true;
                    reportJsonEvent(JsonConvert.SerializeObject(new
                    {
                        type = "completed",
                        videoPath = job.VideoPath,
                        accompanimentPath = accompanimentPath,
                        accompanimentGenerated = true
                    }));
                }
                else
                {
                    Console.Error.WriteLine($"[AiPipelineWorker] Vocal separation skipped/failed for '{job.Title}': {sep.ErrorMessage}");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[AiPipelineWorker] Vocal separation error for '{job.Title}': {ex.Message}");
            }
        }

        // Step 2 (~2-3s): 立即執行音高提取產出 .pitch（若有人聲分離暫存軌則優先使用）並通知主程式顯示音準導引帶
        try
        {
            if (job.GeneratePitch)
            {
                if (File.Exists(pitchPath))
                {
                    meta.PitchFile = Path.GetFileName(pitchPath);
                    emittedAnyCompleted = true;
                    reportJsonEvent(JsonConvert.SerializeObject(new
                    {
                        type = "completed",
                        videoPath = job.VideoPath,
                        pitchPath = pitchPath,
                        pitchGenerated = true,
                        accompanimentPath = accompanimentPath,
                        accompanimentGenerated = accompanimentGenerated
                    }));
                }
                else
                {
                    try
                    {
                        string pitchInputPath = (!string.IsNullOrWhiteSpace(tempVocalWavPath) && File.Exists(tempVocalWavPath))
                            ? tempVocalWavPath
                            : job.VideoPath;
                        string? extracted = await _pitchExtractor.ExtractToPitchFileAsync(pitchInputPath, pitchPath, ct);
                        if (!string.IsNullOrWhiteSpace(extracted) && File.Exists(extracted))
                        {
                            meta.PitchFile = Path.GetFileName(extracted);
                            emittedAnyCompleted = true;
                            reportJsonEvent(JsonConvert.SerializeObject(new
                            {
                                type = "completed",
                                videoPath = job.VideoPath,
                                pitchPath = extracted,
                                pitchGenerated = true,
                                accompanimentPath = accompanimentPath,
                                accompanimentGenerated = accompanimentGenerated
                            }));
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"[AiPipelineWorker] Pitch extraction failed for '{job.Title}': {ex.Message}");
                    }
                }
            }
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(tempVocalWavPath))
            {
                try { if (File.Exists(tempVocalWavPath)) File.Delete(tempVocalWavPath); } catch { }
            }
        }

        // Step 3 (Fallback only): 若 LRCLIB 無同步歌詞，改丟背景慢速 Whisper 通道，不阻塞後續歌曲的快速處理
        if (needsWhisperFallback)
        {
            _whisperQueue.Enqueue((job, durationMs));
            _whisperSignal.Release();
        }
        else
        {
            string metaPath = Path.ChangeExtension(job.VideoPath, ".ai.json");
            await File.WriteAllTextAsync(metaPath, JsonConvert.SerializeObject(meta, Formatting.Indented), ct);
        }

        if (!emittedAnyCompleted)
        {
            reportJsonEvent(JsonConvert.SerializeObject(new
            {
                type = "completed",
                videoPath = job.VideoPath,
                assPath = File.Exists(assPath) ? assPath : null,
                pitchPath = File.Exists(pitchPath) ? pitchPath : null,
                accompanimentPath = accompanimentPath,
                lyricsGenerated = meta.LyricsSource is "lrclib_aligned" or "whisper_only",
                pitchGenerated = File.Exists(pitchPath),
                accompanimentGenerated = accompanimentGenerated,
                metadata = meta
            }));
        }

        reportJsonEvent(JsonConvert.SerializeObject(new
        {
            type = "job_done",
            videoPath = job.VideoPath,
            assPath = File.Exists(assPath) ? assPath : null,
            pitchPath = File.Exists(pitchPath) ? pitchPath : null,
            accompanimentPath = accompanimentPath,
            lyricsGenerated = meta.LyricsSource is "lrclib_aligned" or "whisper_only",
            pitchGenerated = File.Exists(pitchPath),
            accompanimentGenerated = accompanimentGenerated,
            metadata = meta
        }));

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
        // 先讀取並排空 stderr 再等待結束，避免 stderr 緩衝區滿造成 pipe deadlock
        string stderr = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        if (proc.ExitCode != 0)
        {
            string trimmed = stderr.Trim();
            string snippet = trimmed.Length > 500 ? "..." + trimmed[^500..] : trimmed;
            throw new InvalidOperationException(
                string.IsNullOrEmpty(snippet)
                    ? $"ffmpeg 解碼失敗 (ExitCode={proc.ExitCode})。"
                    : $"ffmpeg 解碼失敗 (ExitCode={proc.ExitCode})：{snippet}");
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
        // 多國語言保護：若含日文假名 (ぁ-ん/ァ-ン) 或韓文諺文 (가-힣)，保持原語言不轉繁體
        foreach (char c in text)
        {
            if ((c >= 0x3040 && c <= 0x30FF) || (c >= 0xAC00 && c <= 0xD7AF))
                return text;
        }
        const uint LCMAP_TRADITIONAL_CHINESE = 0x04000000;
        int len = LCMapStringEx("zh-TW", LCMAP_TRADITIONAL_CHINESE, text, text.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (len <= 0) return text;
        var buffer = new char[len];
        int written = LCMapStringEx("zh-TW", LCMAP_TRADITIONAL_CHINESE, text, text.Length, buffer, len, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return written > 0 ? new string(buffer, 0, written) : text;
    }

    public static HardwareProfile DetectHardware()
    {
        // 低記憶體 (< 6GB) 採保守 CPU 策略避免老筆電 OOM；6GB 以上允許探測 DirectML（失敗時由 VocalSeparator 安全降級至 CPU）
        const long MinGpuMemoryBytes = 6L * 1024 * 1024 * 1024;
        long totalAvailableBytes = 0;
        try
        {
            totalAvailableBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        }
        catch
        {
            // 無法偵測記憶體時採保守 CPU 策略
        }

        bool allowDirectMl = totalAvailableBytes >= MinGpuMemoryBytes;
        return new HardwareProfile
        {
            UseGpu = allowDirectMl,
            ExecutionProvider = allowDirectMl ? "DirectML" : "CPU",
            RecommendedWhisperModel = "ggml-small-q5_1.bin",
            MaxCpuThreads = Math.Max(1, Environment.ProcessorCount / 2)
        };
    }

    public void Dispose()
    {
        _signal.Dispose();
        _whisperSignal.Dispose();
        _lrclib.Dispose();
        _whisper.Dispose();
        _vocalSeparator.Dispose();
    }
}

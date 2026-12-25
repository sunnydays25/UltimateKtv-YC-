using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UltimateKtv.AiSidecar.Models;
using Whisper.net;
using Whisper.net.Ggml;

namespace UltimateKtv.AiSidecar.Services;

public sealed record WhisperTranscriptionResult(
    IReadOnlyList<WordTimestamp> Words,
    IReadOnlyList<LrcLineEntry> Segments,
    string ModelName);

/// <summary>
/// Whisper.net 1.9.6 本地語音辨識封裝：
/// 首次使用自動下載 ggml-small-q5_1.bin 至 Models/ 目錄，
/// 透過 ffmpeg 擷取 16kHz 單聲道 WAV 並回傳逐字時間戳；離線或失敗時安全降級不崩潰。
/// </summary>
public sealed class WhisperTranscriber : IDisposable
{
    private readonly string _ffmpegPath;
    private readonly HardwareProfile _hardware;
    private readonly string _modelsDir;
    private readonly string _modelFileName;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private WhisperFactory? _factory;
    private bool _disposed;

    public WhisperTranscriber(string ffmpegPath, HardwareProfile hardware, string? modelsDirectory = null)
    {
        _ffmpegPath = ffmpegPath;
        _hardware = hardware;
        _modelsDir = string.IsNullOrWhiteSpace(modelsDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "Models")
            : modelsDirectory;
        _modelFileName = string.IsNullOrWhiteSpace(hardware.RecommendedWhisperModel)
            ? "ggml-small-q5_1.bin"
            : hardware.RecommendedWhisperModel;
    }

    /// <summary>
    /// 確保 GGML 模型存在於 Models/ 目錄；若缺失則自動從 Hugging Face 下載。
    /// 離線或下載失敗時回傳 null。
    /// </summary>
    public async Task<string?> EnsureModelAsync(CancellationToken ct)
    {
        string modelPath = Path.Combine(_modelsDir, _modelFileName);
        if (File.Exists(modelPath) && new FileInfo(modelPath).Length > 0)
        {
            return modelPath;
        }

        await _initLock.WaitAsync(ct);
        try
        {
            if (File.Exists(modelPath) && new FileInfo(modelPath).Length > 0)
            {
                return modelPath;
            }

            Directory.CreateDirectory(_modelsDir);
            string tempPath = modelPath + ".downloading";

            try
            {
                using var modelStream = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(
                    GgmlType.Small,
                    QuantizationType.Q5_1,
                    ct);

                await using (var fileWriter = File.Create(tempPath))
                {
                    await modelStream.CopyToAsync(fileWriter, ct);
                }

                File.Move(tempPath, modelPath, overwrite: true);
                return modelPath;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDeleteFile(tempPath);
                throw;
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempPath);
                Console.Error.WriteLine($"[WhisperTranscriber] Model download failed ({_modelFileName}): {ex.Message}");
                return null;
            }
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>
    /// 擷取 16kHz 單聲道 WAV 並執行 Whisper 辨識，回傳逐字時間戳與分段歌詞。
    /// 任何錯誤皆安全降級回傳 null。
    /// </summary>
    public async Task<WhisperTranscriptionResult?> TranscribeAsync(string videoPath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
        {
            return null;
        }

        string? modelPath = await EnsureModelAsync(ct);
        if (string.IsNullOrEmpty(modelPath))
        {
            return null;
        }

        string tempWav = Path.Combine(Path.GetTempPath(), $"ultimatektv_whisper_{Guid.NewGuid():N}.wav");
        try
        {
            await AiPipelineWorker.Extract16kMonoWavAsync(_ffmpegPath, videoPath, tempWav, ct);

            var factory = await GetOrCreateFactoryAsync(modelPath, ct);
            if (factory is null)
            {
                return null;
            }

            using var processor = factory.CreateBuilder()
                .WithLanguage("auto")
                .WithThreads(Math.Max(1, _hardware.MaxCpuThreads))
                .WithTokenTimestamps()
                .Build();

            var words = new List<WordTimestamp>();
            var segments = new List<LrcLineEntry>();

            await using var wavStream = File.OpenRead(tempWav);
            await foreach (var segment in processor.ProcessAsync(wavStream, ct))
            {
                string segText = CleanWhisperText(segment.Text);
                if (string.IsNullOrWhiteSpace(segText)) continue;

                int segStartMs = Math.Max(0, (int)segment.Start.TotalMilliseconds);
                int segEndMs = Math.Max(segStartMs + 100, (int)segment.End.TotalMilliseconds);
                segments.Add(new LrcLineEntry(segStartMs, segText));

                int addedTokens = 0;
                if (segment.Tokens is { Length: > 0 })
                {
                    foreach (var token in segment.Tokens)
                    {
                        string tokText = CleanWhisperText(token.Text);
                        if (string.IsNullOrWhiteSpace(tokText)) continue;

                        // Whisper.net WhisperToken.Start / End 單位為 centiseconds (10ms)
                        int startMs = Math.Max(0, (int)(token.Start * 10L));
                        int endMs = Math.Max(startMs + 40, (int)(token.End * 10L));
                        words.Add(new WordTimestamp(tokText, startMs, endMs));
                        addedTokens++;
                    }
                }

                // 若該分段無有效 token 時間戳，按字數均分補間
                if (addedTokens == 0)
                {
                    var fallbackTokens = LyricsAligner.TokenizeForKaraoke(segText);
                    if (fallbackTokens.Count > 0)
                    {
                        double step = (double)(segEndMs - segStartMs) / fallbackTokens.Count;
                        for (int i = 0; i < fallbackTokens.Count; i++)
                        {
                            int s = segStartMs + (int)Math.Round(i * step);
                            int e = Math.Max(s + 40, segStartMs + (int)Math.Round((i + 1) * step));
                            words.Add(new WordTimestamp(fallbackTokens[i], s, e));
                        }
                    }
                }
            }

            return new WhisperTranscriptionResult(words, segments, _modelFileName);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[WhisperTranscriber] Transcription failed for '{Path.GetFileName(videoPath)}': {ex.Message}");
            return null;
        }
        finally
        {
            TryDeleteFile(tempWav);
        }
    }

    private async Task<WhisperFactory?> GetOrCreateFactoryAsync(string modelPath, CancellationToken ct)
    {
        if (_factory is not null) return _factory;

        await _initLock.WaitAsync(ct);
        try
        {
            if (_disposed) return null;
            _factory ??= WhisperFactory.FromPath(modelPath);
            return _factory;
        }
        finally
        {
            _initLock.Release();
        }
    }

    private static string CleanWhisperText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string trimmed = raw.Trim();
        // 過濾 Whisper 控制符號如 [_BEG_]、[BLANK_AUDIO]、[音樂] 等
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            return string.Empty;
        }
        return trimmed;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // 忽略暫存檔清理失敗
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _factory?.Dispose();
        _factory = null;
        _initLock.Dispose();
    }
}

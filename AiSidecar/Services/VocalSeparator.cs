using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using UltimateKtv.AiSidecar.Models;

namespace UltimateKtv.AiSidecar.Services;

/// <summary>
/// Phase 2 AI 人聲分離結果。
/// </summary>
public sealed class VocalSeparationResult
{
    public bool Success { get; init; }
    public string? AccompanimentPath { get; init; }
    public string? TempVocalWavPath { get; init; }
    public string ExecutionProviderUsed { get; init; } = "CPU";
    public string? ModelName { get; init; }
    public string? ErrorMessage { get; init; }

    public static VocalSeparationResult Failed(string error) => new()
    {
        Success = false,
        ErrorMessage = error
    };
}

/// <summary>
/// 純 C# (.NET 8) HT-Demucs ONNX 人聲分離服務。
/// 優先使用 Microsoft.ML.OnnxRuntime.DirectML (GPU)，失敗時自動降級至 CPU；
/// 記憶體不足或模型尚未就緒時優雅失敗，絕不造成 Sidecar 崩潰。
/// 輸出 &lt;song&gt;.inst.m4a 伴唱檔（永不覆蓋原影片）與暫存人聲 WAV 供 Whisper / PitchExtractor 使用。
/// </summary>
public sealed class VocalSeparator : IDisposable
{
    public const string DefaultModelFileName = "htdemucs.onnx";
    public const int TargetSampleRate = 44100;
    public const int TargetChannels = 2;

    // 預設每段推論長度 (~7.8 秒 @ 44.1kHz，為標準 HT-Demucs 固定輸入長度)
    private const int DefaultChunkSamples = 343980;
    private const double OverlapRatio = 0.10;

    // 低於此可用記憶體門檻時拒絕啟動 ONNX 推論，避免 4GB 老機台 OOM
    private const long MinAvailableMemoryBytes = 1200L * 1024 * 1024;

    private readonly string _ffmpegPath;
    private readonly string _modelsDirectory;
    private readonly HardwareProfile _hardware;
    private readonly string? _modelDownloadUrl;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _sessionLock = new(1, 1);

    private InferenceSession? _session;
    private string _activeProvider = "CPU";
    private bool _disposed;

    public VocalSeparator(
        string ffmpegPath,
        string? modelsDirectory = null,
        HardwareProfile? hardware = null,
        string? modelDownloadUrl = null,
        HttpClient? httpClient = null)
    {
        _ffmpegPath = ffmpegPath;
        _modelsDirectory = modelsDirectory ?? Path.Combine(AppContext.BaseDirectory, "Models");
        _hardware = hardware ?? AiPipelineWorker.DetectHardware();
        _modelDownloadUrl = modelDownloadUrl ?? Environment.GetEnvironmentVariable("KTV_HTDEMUCS_URL");
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
    }

    /// <summary>取得與原影片同目錄的伴唱檔路徑 (&lt;song&gt;.inst.m4a)。</summary>
    public static string GetAccompanimentPath(string videoPath) =>
        Path.ChangeExtension(videoPath, ".inst.m4a");

    /// <summary>
    /// 執行人聲分離：
    /// 1. 檢查記憶體安全門檻與模型檔案（若不存在且有設定下載網址則自動下載）。
    /// 2. 以 ffmpeg 解碼為 44.1kHz 立體聲 WAV。
    /// 3. 分段 (Overlap-Add) 透過 HT-Demucs ONNX 分離出伴唱與人聲。
    /// 4. 將伴唱編碼為 &lt;song&gt;.inst.m4a（原子寫入，永不覆蓋原影片），並保留暫存人聲 WAV 路徑供後續管線使用。
    /// </summary>
    public async Task<VocalSeparationResult> SeparateAsync(
        string videoPath,
        bool forceOverwrite = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            return VocalSeparationResult.Failed("找不到輸入影片檔案。");

        string instPath = GetAccompanimentPath(videoPath);
        if (string.Equals(Path.GetFullPath(instPath), Path.GetFullPath(videoPath), StringComparison.OrdinalIgnoreCase))
            return VocalSeparationResult.Failed("輸出伴唱路徑與原影片相同，已中止以保護原檔。");

        if (!forceOverwrite && File.Exists(instPath))
        {
            return new VocalSeparationResult
            {
                Success = true,
                AccompanimentPath = instPath,
                ExecutionProviderUsed = _activeProvider,
                ModelName = DefaultModelFileName
            };
        }

        if (!HasSufficientMemory(out long availableBytes))
        {
            return VocalSeparationResult.Failed(
                $"可用記憶體不足 ({availableBytes / (1024 * 1024)} MB < {MinAvailableMemoryBytes / (1024 * 1024)} MB)，略過 AI 人聲分離以避免 OOM。");
        }

        string? modelPath = await EnsureModelAvailableAsync(ct);
        if (modelPath == null)
        {
            return VocalSeparationResult.Failed(
                $"找不到 {DefaultModelFileName}（目錄：{_modelsDirectory}），已略過 AI 人聲分離。");
        }

        string tempDir = Path.Combine(Path.GetTempPath(), "UltimateKtv_VocalSep", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        string inputWav = Path.Combine(tempDir, "input_44k.wav");
        string instWav = Path.Combine(tempDir, "accompaniment.wav");
        string vocalWav = Path.Combine(Path.GetTempPath(), $"uktv_vocal_{Guid.NewGuid():N}.wav");
        string tempInstM4a = instPath + ".tmp.m4a";

        try
        {
            await DecodeTo44kStereoWavAsync(_ffmpegPath, videoPath, inputWav, ct);

            (float[] left, float[] right) = ReadStereoPcm16Wav(inputWav);
            if (left.Length == 0)
                return VocalSeparationResult.Failed("解碼後的音訊長度為 0。");

            var session = await GetOrCreateSessionAsync(modelPath, ct);
            if (session == null)
                return VocalSeparationResult.Failed("無法初始化 HT-Demucs ONNX 推論工作階段。");

            (float[] instL, float[] instR, float[] vocL, float[] vocR) = await Task.Run(
                () => RunChunkedInference(session, left, right, ct), ct);

            WriteStereoPcm16Wav(instWav, instL, instR, TargetSampleRate);
            WriteStereoPcm16Wav(vocalWav, vocL, vocR, TargetSampleRate);

            await EncodeToM4aAsync(_ffmpegPath, instWav, tempInstM4a, ct);

            // 原子替換目標 .inst.m4a，確保主程式不會讀到寫一半的檔案
            File.Move(tempInstM4a, instPath, overwrite: true);

            return new VocalSeparationResult
            {
                Success = true,
                AccompanimentPath = instPath,
                TempVocalWavPath = vocalWav,
                ExecutionProviderUsed = _activeProvider,
                ModelName = DefaultModelFileName
            };
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(vocalWav);
            TryDeleteFile(tempInstM4a);
            throw;
        }
        catch (OutOfMemoryException ex)
        {
            TryDeleteFile(vocalWav);
            TryDeleteFile(tempInstM4a);
            return VocalSeparationResult.Failed($"AI 人聲分離記憶體不足：{ex.Message}");
        }
        catch (Exception ex)
        {
            TryDeleteFile(vocalWav);
            TryDeleteFile(tempInstM4a);
            return VocalSeparationResult.Failed($"AI 人聲分離失敗：{ex.Message}");
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private async Task<string?> EnsureModelAvailableAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(_modelsDirectory);
        string modelPath = Path.Combine(_modelsDirectory, DefaultModelFileName);
        if (File.Exists(modelPath) && new FileInfo(modelPath).Length > 1024 * 1024)
            return modelPath;

        if (string.IsNullOrWhiteSpace(_modelDownloadUrl))
            return null;

        string tmpPath = modelPath + ".downloading";
        try
        {
            using var resp = await _http.GetAsync(_modelDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
                return null;

            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(tmpPath))
            {
                await src.CopyToAsync(dst, ct);
            }

            File.Move(tmpPath, modelPath, overwrite: true);
            return modelPath;
        }
        catch
        {
            TryDeleteFile(tmpPath);
            return null;
        }
    }

    private async Task<InferenceSession?> GetOrCreateSessionAsync(string modelPath, CancellationToken ct)
    {
        if (_session != null) return _session;

        await _sessionLock.WaitAsync(ct);
        try
        {
            if (_session != null) return _session;

            // 優先嘗試 DirectML GPU 推論
            if (_hardware.UseGpu || string.Equals(_hardware.ExecutionProvider, "DirectML", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var dmlOptions = new SessionOptions
                    {
                        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                        EnableMemoryPattern = false,
                        ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
                    };
                    dmlOptions.AppendExecutionProvider_DML(0);
                    _session = new InferenceSession(modelPath, dmlOptions);
                    _activeProvider = "DirectML";
                    return _session;
                }
                catch
                {
                    // DirectML 不可用或裝置初始化失敗時自動降級至 CPU
                }
            }

            var cpuOptions = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                IntraOpNumThreads = Math.Max(1, _hardware.MaxCpuThreads),
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
            };
            _session = new InferenceSession(modelPath, cpuOptions);
            _activeProvider = "CPU";
            return _session;
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    private static (float[] InstL, float[] InstR, float[] VocL, float[] VocR) RunChunkedInference(
        InferenceSession session,
        float[] left,
        float[] right,
        CancellationToken ct)
    {
        int totalSamples = left.Length;
        var inputMeta = session.InputMetadata.First();
        string inputName = inputMeta.Key;
        int[] dims = inputMeta.Value.Dimensions;

        int chunkSamples = DefaultChunkSamples;
        if (dims.Length >= 3 && dims[2] > 0)
            chunkSamples = dims[2];

        int overlap = (int)(chunkSamples * OverlapRatio);
        int hop = Math.Max(1, chunkSamples - overlap);

        var instL = new float[totalSamples];
        var instR = new float[totalSamples];
        var vocL = new float[totalSamples];
        var vocR = new float[totalSamples];
        var weightSum = new float[totalSamples];

        // 預先建立梯形淡入淡出窗函式 (Overlap-Add)
        var window = BuildCrossfadeWindow(chunkSamples, overlap);
        var inputBuffer = new float[TargetChannels * chunkSamples];

        for (int offset = 0; offset < totalSamples; offset += hop)
        {
            ct.ThrowIfCancellationRequested();

            int copyLen = Math.Min(chunkSamples, totalSamples - offset);
            Array.Clear(inputBuffer, 0, inputBuffer.Length);
            Array.Copy(left, offset, inputBuffer, 0, copyLen);
            Array.Copy(right, offset, inputBuffer, chunkSamples, copyLen);

            var tensor = new DenseTensor<float>(inputBuffer, new[] { 1, TargetChannels, chunkSamples });
            using var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(inputName, tensor) });
            var outputTensor = results.First().AsTensor<float>();
            var outDims = outputTensor.Dimensions;

            // 支援標準 4-stem [1, 4, 2, T] (0:drums, 1:bass, 2:other, 3:vocals)
            // 以及 2-stem [1, 2, 2, T] (0:accompaniment, 1:vocals)
            bool isFourStem = outDims.Length == 4 && outDims[1] >= 4;
            bool isTwoStem = outDims.Length == 4 && outDims[1] == 2;
            if (!isFourStem && !isTwoStem)
                throw new InvalidOperationException($"不支援的 HT-Demucs 輸出張量維度：[{string.Join(",", outDims.ToArray())}]");

            for (int i = 0; i < copyLen; i++)
            {
                float w = window[i];
                int dst = offset + i;

                float vL, vR, aL, aR;
                if (isFourStem)
                {
                    aL = outputTensor[0, 0, 0, i] + outputTensor[0, 1, 0, i] + outputTensor[0, 2, 0, i];
                    aR = outputTensor[0, 0, 1, i] + outputTensor[0, 1, 1, i] + outputTensor[0, 2, 1, i];
                    vL = outputTensor[0, 3, 0, i];
                    vR = outputTensor[0, 3, 1, i];
                }
                else
                {
                    aL = outputTensor[0, 0, 0, i];
                    aR = outputTensor[0, 0, 1, i];
                    vL = outputTensor[0, 1, 0, i];
                    vR = outputTensor[0, 1, 1, i];
                }

                instL[dst] += aL * w;
                instR[dst] += aR * w;
                vocL[dst] += vL * w;
                vocR[dst] += vR * w;
                weightSum[dst] += w;
            }

            if (offset + chunkSamples >= totalSamples)
                break;
        }

        for (int i = 0; i < totalSamples; i++)
        {
            float w = weightSum[i];
            if (w > 1e-6f)
            {
                instL[i] = Math.Clamp(instL[i] / w, -1f, 1f);
                instR[i] = Math.Clamp(instR[i] / w, -1f, 1f);
                vocL[i] = Math.Clamp(vocL[i] / w, -1f, 1f);
                vocR[i] = Math.Clamp(vocR[i] / w, -1f, 1f);
            }
        }

        return (instL, instR, vocL, vocR);
    }

    private static float[] BuildCrossfadeWindow(int length, int overlap)
    {
        var w = new float[length];
        Array.Fill(w, 1.0f);
        int fade = Math.Min(overlap, length / 2);
        for (int i = 0; i < fade; i++)
        {
            float ramp = (i + 1f) / (fade + 1f);
            w[i] = ramp;
            w[length - 1 - i] = ramp;
        }
        return w;
    }

    private static bool HasSufficientMemory(out long availableBytes)
    {
        var memInfo = GC.GetGCMemoryInfo();
        availableBytes = memInfo.TotalAvailableMemoryBytes;
        return availableBytes <= 0 || availableBytes >= MinAvailableMemoryBytes;
    }

    public static async Task DecodeTo44kStereoWavAsync(string ffmpegPath, string inputMedia, string outputWav, CancellationToken ct)
    {
        await RunFfmpegAsync(
            ffmpegPath,
            $"-y -i \"{inputMedia}\" -vn -ac {TargetChannels} -ar {TargetSampleRate} -c:a pcm_s16le -f wav \"{outputWav}\"",
            ct);
    }

    public static async Task EncodeToM4aAsync(string ffmpegPath, string inputWav, string outputM4a, CancellationToken ct)
    {
        await RunFfmpegAsync(
            ffmpegPath,
            $"-y -i \"{inputWav}\" -c:a aac -b:a 192k -movflags +faststart \"{outputM4a}\"",
            ct);
    }

    private static async Task RunFfmpegAsync(string ffmpegPath, string arguments, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("無法啟動 ffmpeg。");
        string stderr = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"ffmpeg 執行失敗 (ExitCode={proc.ExitCode}): {stderr.Trim()}");
    }

    private static (float[] Left, float[] Right) ReadStereoPcm16Wav(string wavPath)
    {
        using var fs = File.OpenRead(wavPath);
        using var br = new BinaryReader(fs);

        if (fs.Length < 44) return (Array.Empty<float>(), Array.Empty<float>());

        // 跳過 RIFF 檔頭，尋找 "data" chunk
        fs.Position = 12;
        int dataSize = 0;
        while (fs.Position + 8 <= fs.Length)
        {
            string chunkId = new(br.ReadChars(4));
            int chunkSize = br.ReadInt32();
            if (chunkId == "data")
            {
                dataSize = Math.Min(chunkSize, (int)(fs.Length - fs.Position));
                break;
            }
            fs.Position += chunkSize;
        }

        if (dataSize <= 0) return (Array.Empty<float>(), Array.Empty<float>());

        int frameCount = dataSize / 4; // 2 channels * 2 bytes (PCM 16-bit)
        var left = new float[frameCount];
        var right = new float[frameCount];
        const float scale = 1.0f / 32768.0f;

        for (int i = 0; i < frameCount; i++)
        {
            left[i] = br.ReadInt16() * scale;
            right[i] = br.ReadInt16() * scale;
        }

        return (left, right);
    }

    private static void WriteStereoPcm16Wav(string wavPath, float[] left, float[] right, int sampleRate)
    {
        int frames = Math.Min(left.Length, right.Length);
        int dataSize = frames * 4;

        using var fs = File.Create(wavPath);
        using var bw = new BinaryWriter(fs);

        bw.Write("RIFF".ToCharArray());
        bw.Write(36 + dataSize);
        bw.Write("WAVE".ToCharArray());
        bw.Write("fmt ".ToCharArray());
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)2); // Stereo
        bw.Write(sampleRate);
        bw.Write(sampleRate * 4);
        bw.Write((short)4);
        bw.Write((short)16);
        bw.Write("data".ToCharArray());
        bw.Write(dataSize);

        for (int i = 0; i < frames; i++)
        {
            bw.Write((short)Math.Clamp((int)Math.Round(left[i] * 32767f), short.MinValue, short.MaxValue));
            bw.Write((short)Math.Clamp((int)Math.Round(right[i] * 32767f), short.MinValue, short.MaxValue));
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _session?.Dispose();
        _sessionLock.Dispose();
    }
}

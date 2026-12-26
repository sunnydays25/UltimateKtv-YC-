using System;
using System.Collections.Generic;
using System.IO;

namespace UltimateKtv
{
    /// <summary>
    /// 描述單一可由模型下載精靈管理與驗證的 AI 模型。
    /// 無 WPF 相依性，可供單元測試專案直接連結使用。
    /// </summary>
    public sealed record AiModelDescriptor(
        string Id,
        string DisplayName,
        string FileName,
        string Description,
        string DefaultUrl,
        long ExpectedBytes,
        string ExpectedSha256,
        int MinRecommendedRamGb,
        bool IsOptional);

    /// <summary>
    /// 內建 AI 模型目錄與路徑解析工具。
    /// </summary>
    public static class AiModelCatalog
    {
        public const string WhisperModelId = "whisper-small-q5_1";
        public const string HtDemucsModelId = "htdemucs-onnx";
        public const string HtDemucsEnvVar = "KTV_HTDEMUCS_URL";

        /// <summary>Whisper 語音轉錄模型 (small-q5_1)。預設指向本專案自託管 Releases (deps-ai-models)；Hugging Face 為上游備援來源。</summary>
        public static AiModelDescriptor WhisperSmallQ5_1 { get; } = new(
            Id: WhisperModelId,
            DisplayName: "Whisper 語音轉錄模型 (small-q5_1)",
            FileName: "ggml-small-q5_1.bin",
            Description: "用於 AI 自動產生逐字歌詞時間軸與歌曲語音辨識，建議系統記憶體 4 GB 以上。預設自本專案 Releases (deps-ai-models) 下載，亦可手動填入 Hugging Face 鏡像網址 (ggerganov/whisper.cpp)。",
            DefaultUrl: "https://github.com/sunnydays25/UltimateKtv-YC-/releases/download/deps-ai-models/ggml-small-q5_1.bin",
            ExpectedBytes: 190_085_487L,
            ExpectedSha256: "52914f6730a59593fd6108d21dcac060a35ce569d9d70eec431e5623f387c82f",
            MinRecommendedRamGb: 4,
            IsOptional: false);

        /// <summary>HT-Demucs AI 人聲分離模型 (ONNX，選用)。不預設第三方連結，需由使用者設定或手動放入。</summary>
        public static AiModelDescriptor HtDemucsOnnx { get; } = new(
            Id: HtDemucsModelId,
            DisplayName: "HT-Demucs AI 人聲分離模型 (ONNX)",
            FileName: "htdemucs.onnx",
            Description: "選用模型，用於本地高品質人聲與伴奏分離；運算負載較高，建議系統記憶體 8 GB 以上。",
            DefaultUrl: "",
            ExpectedBytes: 0L,
            ExpectedSha256: "",
            MinRecommendedRamGb: 8,
            IsOptional: true);

        /// <summary>所有支援的 AI 模型清單。</summary>
        public static IReadOnlyList<AiModelDescriptor> Models { get; } = new[]
        {
            WhisperSmallQ5_1,
            HtDemucsOnnx
        };

        /// <summary>取得 AI 模型存放目錄 (&lt;AppDir&gt;\AiSidecar\Models)。</summary>
        public static string GetModelsDirectory()
            => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AiSidecar", "Models");

        /// <summary>取得指定模型在目標目錄中的完整檔案路徑。</summary>
        public static string GetModelPath(AiModelDescriptor model, string? modelsDirectory = null)
        {
            ArgumentNullException.ThrowIfNull(model);
            string dir = string.IsNullOrWhiteSpace(modelsDirectory) ? GetModelsDirectory() : modelsDirectory;
            return Path.Combine(dir, model.FileName);
        }

        /// <summary>
        /// 解析模型實際採用的下載網址。
        /// 優先順序：使用者設定網址 → HT-Demucs 環境變數 KTV_HTDEMUCS_URL → 模型預設網址。
        /// </summary>
        public static string ResolveEffectiveUrl(AiModelDescriptor model, string? configuredUrl = null, string? envVarValue = null)
        {
            ArgumentNullException.ThrowIfNull(model);

            if (!string.IsNullOrWhiteSpace(configuredUrl))
                return configuredUrl.Trim();

            if (string.Equals(model.Id, HtDemucsModelId, StringComparison.OrdinalIgnoreCase))
            {
                string? env = envVarValue ?? Environment.GetEnvironmentVariable(HtDemucsEnvVar);
                if (!string.IsNullOrWhiteSpace(env))
                    return env.Trim();
            }

            return model.DefaultUrl ?? string.Empty;
        }

        /// <summary>將位元組數格式化為易讀字串 (如 181.3 MB)。</summary>
        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            const double KB = 1024.0;
            const double MB = KB * 1024.0;
            const double GB = MB * 1024.0;

            if (bytes >= GB) return $"{bytes / GB:F2} GB";
            if (bytes >= MB) return $"{bytes / MB:F1} MB";
            if (bytes >= KB) return $"{bytes / KB:F1} KB";
            return $"{bytes} B";
        }
    }
}

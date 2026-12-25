using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace UltimateKtv.AiSidecar.Models;

/// <summary>與歌曲同名存放的 .ai.json 處理紀錄，供主程式判斷版本與是否已處理。</summary>
public sealed class AiMetadata
{
    [JsonProperty("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonProperty("processedAtUtc")]
    public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonProperty("lyricsSource")]
    public string LyricsSource { get; set; } = "none"; // "existing_ass" | "lrclib_aligned" | "whisper_only" | "none"

    [JsonProperty("lyricsVerified")]
    public bool LyricsVerified { get; set; }

    [JsonProperty("whisperModel")]
    public string? WhisperModel { get; set; }

    [JsonProperty("accompanimentFile")]
    public string? AccompanimentFile { get; set; }

    [JsonProperty("demucsModel")]
    public string? DemucsModel { get; set; }

    [JsonProperty("pitchFile")]
    public string? PitchFile { get; set; }

    [JsonProperty("duetSegments", NullValueHandling = NullValueHandling.Ignore)]
    public List<DuetSegment>? DuetSegments { get; set; }

    [JsonProperty("duetRoleALabel", NullValueHandling = NullValueHandling.Ignore)]
    public string? DuetRoleALabel { get; set; }

    [JsonProperty("duetRoleBLabel", NullValueHandling = NullValueHandling.Ignore)]
    public string? DuetRoleBLabel { get; set; }
}

/// <summary>合唱／對唱角色時間軸區段（供主程式顯示演唱角色提示）。</summary>
public class DuetSegment
{
    [JsonProperty("startMs")]
    public int StartMs { get; set; }

    [JsonProperty("endMs")]
    public int EndMs { get; set; }

    [JsonProperty("role")]
    public string Role { get; set; } = ""; // "male" | "female" | "duet"
}

/// <summary>對唱／合唱偵測結果（包含時間軸區段與雙角色顯示名稱）。</summary>
public sealed record DuetInfo(
    List<DuetSegment> Segments,
    string? RoleALabel,
    string? RoleBLabel);

/// <summary>單一處理工作項目（YouTube 新歌自動進佇列，或舊歌庫手動加入）。</summary>
public sealed class AiJobRequest
{
    public required string VideoPath { get; init; }
    public required string Title { get; init; }
    public string? Artist { get; init; }
    public double? DurationSeconds { get; init; }
    public bool GenerateLyrics { get; init; } = true;
    public bool GenerateAccompaniment { get; init; } = true; // Phase 2 HT-Demucs 伴奏
    public bool GeneratePitch { get; init; } = true;         // Phase 3 音準旋律
    public bool ForceOverwriteAss { get; init; } = false;     // 預設絕不覆蓋既有手作 .ass
}

/// <summary>單字（或單音節）的時間戳記，單位為毫秒。</summary>
public sealed record WordTimestamp(string Text, int StartMs, int EndMs);

/// <summary>一行已對齊的逐字歌詞。</summary>
public sealed record AlignedLyricLine(int StartMs, int EndMs, IReadOnlyList<WordTimestamp> Words);

/// <summary>LRCLIB 解析後的單行同步歌詞。</summary>
public sealed record LrcLineEntry(int TimeMs, string Text);

/// <summary>硬體推論設定檔（雙環境自動偵測）。</summary>
public sealed class HardwareProfile
{
    public bool UseGpu { get; init; }
    public string ExecutionProvider { get; init; } = "CPU"; // "DirectML" | "CUDA" | "CPU"
    public string RecommendedWhisperModel { get; init; } = "ggml-small-q5_1.bin";
    public int MaxCpuThreads { get; init; } = Math.Max(1, Environment.ProcessorCount / 2);
}

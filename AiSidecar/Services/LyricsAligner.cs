using System;
using System.Collections.Generic;
using System.Linq;
using UltimateKtv.AiSidecar.Models;

namespace UltimateKtv.AiSidecar.Services;

/// <summary>
/// 純 C# 混合歌詞對齊器：
/// 將 LRCLIB 的正確繁體歌詞（逐行時間戳）與 Whisper 辨識出的逐字時間戳對齊，
/// 產出精準的 KTV 逐字 \k 變色時間軸；若某行缺少 Whisper 匹配則自動平滑補間。
/// </summary>
public static class LyricsAligner
{
    /// <summary>
    /// 將同步 LRC 行與 Whisper 字級時間戳對齊。
    /// </summary>
    public static IReadOnlyList<AlignedLyricLine> AlignSyncedLrcWithWhisper(
        IReadOnlyList<LrcLineEntry> lrcLines,
        IReadOnlyList<WordTimestamp> whisperWords,
        int totalDurationMs)
    {
        var aligned = new List<AlignedLyricLine>(lrcLines.Count);

        for (int i = 0; i < lrcLines.Count; i++)
        {
            int lineStart = lrcLines[i].TimeMs;
            int nextStart = i + 1 < lrcLines.Count
                ? lrcLines[i + 1].TimeMs
                : Math.Max(lineStart + 4000, totalDurationMs);
            int lineEnd = Math.Max(lineStart + 300, Math.Min(nextStart, lineStart + 12000));

            var tokens = TokenizeForKaraoke(lrcLines[i].Text);
            if (tokens.Count == 0) continue;

            // 篩選落在這一行時間窗口內的 Whisper 字詞（前後各留 400ms 容錯）
            var windowWords = whisperWords
                .Where(w => w.EndMs >= lineStart - 400 && w.StartMs <= lineEnd + 400)
                .ToList();

            var wordTimings = AlignLineTokens(tokens, lineStart, lineEnd, windowWords);
            aligned.Add(new AlignedLyricLine(wordTimings[0].StartMs, wordTimings[^1].EndMs, wordTimings));
        }

        return aligned;
    }

    /// <summary>
    /// 將單行歌詞切分為 KTV 變色單位：中/日/韓文逐字切分，英文按單字（含尾隨空白）切分。
    /// </summary>
    public static IReadOnlyList<string> TokenizeForKaraoke(string line)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (IsCjk(c))
            {
                tokens.Add(c.ToString());
                i++;
            }
            else
            {
                int start = i;
                while (i < line.Length && !char.IsWhiteSpace(line[i]) && !IsCjk(line[i]))
                {
                    i++;
                }
                string word = line[start..i];
                if (i < line.Length && char.IsWhiteSpace(line[i]))
                {
                    word += " ";
                }
                tokens.Add(word);
            }
        }
        return tokens;
    }

    private static IReadOnlyList<WordTimestamp> AlignLineTokens(
        IReadOnlyList<string> tokens,
        int lineStart,
        int lineEnd,
        IReadOnlyList<WordTimestamp> windowWords)
    {
        // 若 Whisper 在該窗口內有偵測到字詞，取其有效起訖邊界做動態比例對應
        int effectiveStart = lineStart;
        int effectiveEnd = lineEnd;

        if (windowWords.Count > 0)
        {
            effectiveStart = Math.Clamp(windowWords[0].StartMs, lineStart - 300, lineEnd - 200);
            effectiveEnd = Math.Clamp(windowWords[^1].EndMs, effectiveStart + 200, lineEnd + 300);
        }

        // 若 Whisper 字數與目標 token 數相同或極接近，直接按序錨定時間並確保單調遞增
        if (windowWords.Count == tokens.Count)
        {
            var exact = new List<WordTimestamp>(tokens.Count);
            int prevEnd = effectiveStart;
            for (int i = 0; i < tokens.Count; i++)
            {
                int s = Math.Max(prevEnd, windowWords[i].StartMs);
                int e = Math.Max(s + 50, windowWords[i].EndMs);
                exact.Add(new WordTimestamp(tokens[i], s, e));
                prevEnd = e;
            }
            return exact;
        }

        // 否則依據有效起訖區間，按字元權重平滑分配每個 token 的 \k 時間
        double totalWeight = tokens.Sum(t => Math.Max(1.0, t.Trim().Length * (IsCjk(t[0]) ? 1.0 : 0.65)));
        double cursor = effectiveStart;
        double span = Math.Max(200, effectiveEnd - effectiveStart);

        var result = new List<WordTimestamp>(tokens.Count);
        for (int i = 0; i < tokens.Count; i++)
        {
            double weight = Math.Max(1.0, tokens[i].Trim().Length * (IsCjk(tokens[i][0]) ? 1.0 : 0.65));
            int s = (int)Math.Round(cursor);
            cursor += span * (weight / totalWeight);
            int e = i == tokens.Count - 1 ? effectiveEnd : Math.Max(s + 40, (int)Math.Round(cursor));
            result.Add(new WordTimestamp(tokens[i], s, e));
        }

        return result;
    }

    private static bool IsCjk(char c) =>
        (c >= 0x4E00 && c <= 0x9FFF) ||
        (c >= 0x3400 && c <= 0x4DBF) ||
        (c >= 0x3040 && c <= 0x30FF) ||
        (c >= 0xAC00 && c <= 0xD7AF);
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UltimateKtv.AiSidecar.Models;

namespace UltimateKtv.AiSidecar.Services;

public sealed record LrclibResult(
    IReadOnlyList<LrcLineEntry> SyncedLines,
    IReadOnlyList<string> PlainLines,
    string TrackName,
    string ArtistName);

/// <summary>查詢 LRCLIB 公開歌詞庫，優先取得正確同步歌詞，其次純文字歌詞。</summary>
public sealed partial class LrclibClient : IDisposable
{
    private readonly HttpClient _http;

    [GeneratedRegex(@"\[(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?\]")]
    private static partial Regex LrcTimestampRegex();

    [GeneratedRegex(@"[\[\(【（『「][^\]\)】）』」]*[\]\)】）』」]|[《》]")]
    private static partial Regex TitleNoiseRegex();

    [GeneratedRegex(@"[\[\(【（『「][^\]\)】）』」]*$")]
    private static partial Regex UnclosedBracketRegex();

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

    public static string ToSimplifiedChinese(string text)
    {
        if (string.IsNullOrEmpty(text) || !OperatingSystem.IsWindows()) return text;
        const uint LCMAP_SIMPLIFIED_CHINESE = 0x02000000;
        int len = LCMapStringEx("zh-CN", LCMAP_SIMPLIFIED_CHINESE, text, text.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (len <= 0) return text;
        var buffer = new char[len];
        int written = LCMapStringEx("zh-CN", LCMAP_SIMPLIFIED_CHINESE, text, text.Length, buffer, len, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return written > 0 ? new string(buffer, 0, written) : text;
    }

    public static string CleanSearchTitle(string rawTitle)
    {
        var cleaned = TitleNoiseRegex().Replace(rawTitle, " ");
        cleaned = UnclosedBracketRegex().Replace(cleaned, " ");
        cleaned = Regex.Replace(cleaned, @"\b(official|mv|hd|4k|lyrics?|動態歌詞|純享版|完整版|高音質|現場版)\b", " ", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"[-_|/]+", " ");
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    public LrclibClient(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("UltimateKtv-AiSidecar/1.0");
        }
    }

    public async Task<LrclibResult?> SearchAsync(string title, string? artist, double? durationSeconds, CancellationToken ct)
    {
        var candidates = BuildCandidateQueries(title, artist);
        LrclibResult? plainFallback = null;

        foreach (var query in candidates)
        {
            var result = await QueryLrclibAsync(query, title, artist, durationSeconds, ct);
            if (result is null) continue;
            if (result.SyncedLines.Count > 0) return result;
            plainFallback ??= result;
        }

        return plainFallback;
    }

    internal static IReadOnlyList<string> BuildCandidateQueries(string title, string? artist)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();

        void AddWithSimplified(string? q)
        {
            if (string.IsNullOrWhiteSpace(q)) return;
            var trimmed = Regex.Replace(q, @"\s+", " ").Trim();
            if (trimmed.Length == 0) return;
            if (seen.Add(trimmed)) list.Add(trimmed);

            var simp = ToSimplifiedChinese(trimmed);
            if (!string.IsNullOrWhiteSpace(simp) && seen.Add(simp)) list.Add(simp);
        }

        var cleanTitle = CleanSearchTitle(title);
        var primary = string.IsNullOrWhiteSpace(artist) ? cleanTitle : $"{artist} {cleanTitle}";
        AddWithSimplified(primary);

        // 若標題含 '-'（如「當我娶過她-何深彰」或「賀一航 - 請先說你好」），嘗試對調順序（歌名 歌手 <-> 歌手 歌名）
        var strippedBrackets = UnclosedBracketRegex().Replace(TitleNoiseRegex().Replace(title, " "), " ");
        var dashParts = strippedBrackets
            .Split(new[] { '-', '－', '—', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(CleanSearchTitle)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();

        if (dashParts.Count >= 2)
        {
            AddWithSimplified($"{dashParts[1]} {dashParts[0]}");
            AddWithSimplified($"{dashParts[0]} {dashParts[1]}");
        }

        // 保底：若標題中英/拼音混雜（如「費玉清 Fei Yu-Ching 一翦梅 Yi Jian Mei」），只萃取中文詞彙重查
        var cjkOnly = string.Join(" ", Regex.Matches(cleanTitle, @"[\u4E00-\u9FFF]+").Select(m => m.Value)).Trim();
        if (!string.IsNullOrWhiteSpace(cjkOnly))
        {
            AddWithSimplified(cjkOnly);
        }

        // 最後保底：單獨查歌名或歌手段（避免翻唱頻道名干擾搜尋）
        if (dashParts.Count >= 2)
        {
            AddWithSimplified(dashParts[0]);
            AddWithSimplified(dashParts[1]);
        }

        return list;
    }

    private async Task<LrclibResult?> QueryLrclibAsync(string query, string title, string? artist, double? durationSeconds, CancellationToken ct)
    {
        var url = $"https://lrclib.net/api/search?q={Uri.EscapeDataString(query)}";

        using var resp = await _http.GetAsync(url, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        var arr = JArray.Parse(json);
        if (arr.Count == 0) return null;

        // 優先挑選有 syncedLyrics 且片長最接近的結果
        JObject? best = null;
        double bestScore = double.NegativeInfinity;

        foreach (var item in arr.OfType<JObject>())
        {
            var synced = item["syncedLyrics"]?.ToString();
            var plain = item["plainLyrics"]?.ToString();
            if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) continue;

            double score = !string.IsNullOrWhiteSpace(synced) ? 100.0 : 50.0;
            if (durationSeconds is double targetDur && item["duration"]?.Type is JTokenType.Float or JTokenType.Integer)
            {
                var diff = Math.Abs(item["duration"]!.Value<double>() - targetDur);
                score -= Math.Min(diff, 60.0);
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = item;
            }
        }

        if (best is null) return null;

        var syncedLines = ParseSyncedLrc(best["syncedLyrics"]?.ToString());
        var plainLines = (best["plainLyrics"]?.ToString() ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        return new LrclibResult(
            syncedLines,
            plainLines,
            best["trackName"]?.ToString() ?? title,
            best["artistName"]?.ToString() ?? artist ?? string.Empty);
    }

    public static IReadOnlyList<LrcLineEntry> ParseSyncedLrc(string? lrcContent)
    {
        if (string.IsNullOrWhiteSpace(lrcContent)) return Array.Empty<LrcLineEntry>();

        var result = new List<LrcLineEntry>();
        foreach (var rawLine in lrcContent.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var matches = LrcTimestampRegex().Matches(rawLine);
            if (matches.Count == 0) continue;

            var text = LrcTimestampRegex().Replace(rawLine, string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text)) continue;

            foreach (Match m in matches)
            {
                int min = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                int sec = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                int ms = 0;
                if (m.Groups[3].Success)
                {
                    var frac = m.Groups[3].Value.PadRight(3, '0')[..3];
                    ms = int.Parse(frac, CultureInfo.InvariantCulture);
                }
                result.Add(new LrcLineEntry((min * 60 + sec) * 1000 + ms, text));
            }
        }

        return result.OrderBy(x => x.TimeMs).ToList();
    }

    public void Dispose() => _http.Dispose();
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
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

    public static string CleanSearchTitle(string rawTitle)
    {
        var cleaned = TitleNoiseRegex().Replace(rawTitle, " ");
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
        var cleanTitle = CleanSearchTitle(title);
        var query = string.IsNullOrWhiteSpace(artist) ? cleanTitle : $"{artist} {cleanTitle}";
        var result = await QueryLrclibAsync(query, title, artist, durationSeconds, ct);
        if (result is not null) return result;

        // 保底：若標題中英/拼音混雜（如「費玉清 Fei Yu-Ching 一翦梅 Yi Jian Mei」），只萃取中文詞彙重查一次
        var cjkOnly = string.Join(" ", Regex.Matches(cleanTitle, @"[\u4E00-\u9FFF]+").Select(m => m.Value)).Trim();
        if (!string.IsNullOrWhiteSpace(cjkOnly) && !string.Equals(cjkOnly, cleanTitle, StringComparison.Ordinal))
        {
            return await QueryLrclibAsync(cjkOnly, title, artist, durationSeconds, ct);
        }

        return null;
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

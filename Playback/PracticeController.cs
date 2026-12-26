using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace UltimateKtv.Playback
{
    /// <summary>單句練唱歌詞資料。</summary>
    public sealed record PracticePhrase(int Index, double StartSec, double EndSec, string Text);

    /// <summary>儲存於歌曲旁的本機練唱筆記（&lt;mediaWithoutExt&gt;.practice.json）。</summary>
    public sealed class PracticeNoteData
    {
        public string SongTitle { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public Dictionary<int, string> PhraseNotes { get; set; } = new();
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// 03 練唱模式純邏輯控制器（無 WPF 相依，可直接由 xUnit 測試）。
    /// 負責 ASS/LRC 句段解析、單句循環防抖、倍速限制與本機筆記讀寫。
    /// </summary>
    public sealed class PracticeController
    {
        public const double MinSpeed = 0.5;
        public const double MaxSpeed = 2.0;
        public const double LoopEndGraceSec = 0.15;
        public const double LoopStartGraceSec = 0.5;
        public const double LoopSeekCooldownSec = 0.35;
        public const double DefaultLastPhraseDurationSec = 4.0;

        public static readonly double[] AllowedSpeeds = { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 };

        private static readonly Regex AssTagRegex = new(@"\{[^}]*\}", RegexOptions.Compiled);
        private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex LrcTimestampRegex = new(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex EnhancedLrcTagRegex = new(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>", RegexOptions.Compiled);
        private static readonly Regex OnlyNoiseCharsRegex = new(@"^[\s\.\·\•\。\…\-_~～●○◦★☆\*\/\\\|,，、!！?？:：;；]+$", RegexOptions.Compiled);
        private static readonly Regex CreditLineRegex = new(
            @"^(?:作詞|作曲|編曲|詞曲|製作人?|監製|混音|母帶|錄音|和聲|演唱|原唱|歌詞來源|詞|曲|Lyrics|Music|Composer|Arranged\s*by|Producer|Mixed\s*by|Mastered\s*by)\s*[:：]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly List<PracticePhrase> _phrases = new();
        private double _lastSeekAtSec = double.NegativeInfinity;

        public IReadOnlyList<PracticePhrase> Phrases => _phrases;
        public int? LoopPhraseIndex { get; private set; }
        public double PlaybackRate { get; private set; } = 1.0;
        public string? MediaPath { get; private set; }
        public string SongTitle { get; private set; } = string.Empty;
        public PracticeNoteData Notes { get; private set; } = new();

        public PracticePhrase? CurrentLoopPhrase =>
            LoopPhraseIndex is int idx && idx >= 0 && idx < _phrases.Count ? _phrases[idx] : null;

        public static double ClampSpeed(double rate)
        {
            if (double.IsNaN(rate) || double.IsInfinity(rate))
            {
                return 1.0;
            }

            double clamped = Math.Clamp(rate, MinSpeed, MaxSpeed);
            double nearest = AllowedSpeeds[0];
            double bestDiff = Math.Abs(clamped - nearest);
            for (int i = 1; i < AllowedSpeeds.Length; i++)
            {
                double diff = Math.Abs(clamped - AllowedSpeeds[i]);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    nearest = AllowedSpeeds[i];
                }
            }
            return nearest;
        }

        public double SetPlaybackRate(double rate)
        {
            PlaybackRate = ClampSpeed(rate);
            return PlaybackRate;
        }

        public void SetSongContext(string? mediaPath, string? songTitle, IEnumerable<PracticePhrase>? phrases, PracticeNoteData? notes = null)
        {
            MediaPath = string.IsNullOrWhiteSpace(mediaPath) ? null : mediaPath;
            SongTitle = (songTitle ?? string.Empty).Trim();
            SetPhrases(phrases);
            Notes = notes ?? (MediaPath != null ? LoadNotes(MediaPath) : new PracticeNoteData { SongTitle = SongTitle });
            if (string.IsNullOrWhiteSpace(Notes.SongTitle) && !string.IsNullOrWhiteSpace(SongTitle))
            {
                Notes.SongTitle = SongTitle;
            }
        }

        public void SetPhrases(IEnumerable<PracticePhrase>? phrases)
        {
            _phrases.Clear();
            if (phrases != null)
            {
                int index = 0;
                foreach (var p in phrases.OrderBy(x => x.StartSec).ThenBy(x => x.EndSec))
                {
                    _phrases.Add(new PracticePhrase(index++, p.StartSec, p.EndSec, p.Text));
                }
            }

            LoopPhraseIndex = null;
            _lastSeekAtSec = double.NegativeInfinity;
        }

        public void SetLoopPhrase(int? index)
        {
            if (index is int idx && idx >= 0 && idx < _phrases.Count)
            {
                LoopPhraseIndex = idx;
            }
            else
            {
                LoopPhraseIndex = null;
            }

            // Reset guard so an explicit selection can loop immediately on the first pass.
            _lastSeekAtSec = double.NegativeInfinity;
        }

        public PracticePhrase? MoveLoopPhrase(int delta)
        {
            if (_phrases.Count == 0)
            {
                LoopPhraseIndex = null;
                return null;
            }

            int current = LoopPhraseIndex ?? (delta >= 0 ? -1 : _phrases.Count);
            int next = Math.Clamp(current + delta, 0, _phrases.Count - 1);
            SetLoopPhrase(next);
            return _phrases[next];
        }

        public int FindActivePhraseIndex(double positionSec)
        {
            if (_phrases.Count == 0) return -1;

            for (int i = 0; i < _phrases.Count; i++)
            {
                var p = _phrases[i];
                if (positionSec >= p.StartSec && positionSec <= p.EndSec)
                {
                    return i;
                }
            }

            // Fallback to most recent phrase that already started.
            int latest = -1;
            for (int i = 0; i < _phrases.Count; i++)
            {
                if (_phrases[i].StartSec <= positionSec)
                {
                    latest = i;
                }
                else
                {
                    break;
                }
            }
            return latest;
        }

        public bool ShouldLoopBack(double positionSec, out double restartSec)
        {
            double nowSec = Environment.TickCount64 / 1000.0;
            return ShouldLoopBack(positionSec, nowSec, out restartSec);
        }

        public bool ShouldLoopBack(double positionSec, double nowSec, out double restartSec)
        {
            restartSec = 0.0;
            var phrase = CurrentLoopPhrase;
            if (phrase == null) return false;

            bool pastEnd = positionSec >= phrase.EndSec + LoopEndGraceSec;
            bool beforeStart = positionSec < phrase.StartSec - LoopStartGraceSec;
            if (!pastEnd && !beforeStart)
            {
                return false;
            }

            if (nowSec - _lastSeekAtSec < LoopSeekCooldownSec)
            {
                return false;
            }

            _lastSeekAtSec = nowSec;
            restartSec = Math.Max(0.0, phrase.StartSec);
            return true;
        }

        public void NotifyManualSeek(double nowSec)
        {
            _lastSeekAtSec = nowSec;
        }

        public static List<PracticePhrase> ParseAssPhrases(string? assContent)
        {
            var raw = new List<(double Start, double End, string Text)>();
            if (string.IsNullOrWhiteSpace(assContent))
            {
                return new List<PracticePhrase>();
            }

            using var reader = new StringReader(assContent);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (!trimmed.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                int colonIdx = trimmed.IndexOf(':');
                if (colonIdx < 0) continue;

                string[] fields = trimmed.Substring(colonIdx + 1).Split(',', 10);
                if (fields.Length < 10) continue;

                if (!TryParseAssTimestamp(fields[1], out double startSec) ||
                    !TryParseAssTimestamp(fields[2], out double endSec))
                {
                    continue;
                }

                if (endSec <= startSec) continue;

                string cleaned = CleanAssText(fields[9]);
                if (ShouldSkipPhraseText(cleaned)) continue;

                raw.Add((startSec, endSec, cleaned));
            }

            raw.Sort((a, b) =>
            {
                int cmp = a.Start.CompareTo(b.Start);
                return cmp != 0 ? cmp : a.End.CompareTo(b.End);
            });

            var result = new List<PracticePhrase>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                result.Add(new PracticePhrase(i, raw[i].Start, raw[i].End, raw[i].Text));
            }
            return result;
        }

        public static List<PracticePhrase> ParseLrcPhrases(string? lrcContent)
        {
            var entries = new List<(double Start, string Text)>();
            if (string.IsNullOrWhiteSpace(lrcContent))
            {
                return new List<PracticePhrase>();
            }

            using var reader = new StringReader(lrcContent);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                var matches = LrcTimestampRegex.Matches(trimmed);
                if (matches.Count == 0) continue;

                string textPart = LrcTimestampRegex.Replace(trimmed, string.Empty);
                textPart = EnhancedLrcTagRegex.Replace(textPart, string.Empty);
                textPart = NormalizeWhitespace(textPart);
                if (ShouldSkipPhraseText(textPart)) continue;

                foreach (Match m in matches)
                {
                    if (TryParseLrcTimestamp(m, out double sec))
                    {
                        entries.Add((sec, textPart));
                    }
                }
            }

            if (entries.Count == 0)
            {
                return new List<PracticePhrase>();
            }

            entries.Sort((a, b) => a.Start.CompareTo(b.Start));

            var result = new List<PracticePhrase>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                double start = entries[i].Start;
                double end;
                if (i + 1 < entries.Count)
                {
                    double nextStart = entries[i + 1].Start;
                    end = nextStart > start + 0.2 ? nextStart : start + 0.5;
                }
                else
                {
                    end = start + DefaultLastPhraseDurationSec;
                }

                result.Add(new PracticePhrase(i, start, end, entries[i].Text));
            }
            return result;
        }

        public static List<PracticePhrase> LoadPhrasesForMedia(string? mediaPath)
        {
            if (string.IsNullOrWhiteSpace(mediaPath))
            {
                return new List<PracticePhrase>();
            }

            try
            {
                string? dir = Path.GetDirectoryName(mediaPath);
                if (string.IsNullOrEmpty(dir)) return new List<PracticePhrase>();

                string basePath = Path.Combine(dir, Path.GetFileNameWithoutExtension(mediaPath));
                string[] assCandidates = { basePath + ".ass", mediaPath + ".ass", basePath + ".ssa", mediaPath + ".ssa" };
                foreach (string path in assCandidates)
                {
                    if (File.Exists(path))
                    {
                        string content = File.ReadAllText(path, Encoding.UTF8);
                        var parsed = ParseAssPhrases(content);
                        if (parsed.Count > 0) return parsed;
                    }
                }

                string[] lrcCandidates = { basePath + ".lrc", mediaPath + ".lrc" };
                foreach (string path in lrcCandidates)
                {
                    if (File.Exists(path))
                    {
                        string content = File.ReadAllText(path, Encoding.UTF8);
                        var parsed = ParseLrcPhrases(content);
                        if (parsed.Count > 0) return parsed;
                    }
                }
            }
            catch
            {
                // Return empty list gracefully on missing or unreadable subtitle files.
            }

            return new List<PracticePhrase>();
        }

        public static List<PracticePhrase> CreateSamplePhrases()
        {
            return new List<PracticePhrase>
            {
                new(0, 12.0, 16.5, "晚風吹過窗邊　燈光映著思念"),
                new(1, 16.8, 21.4, "每一段旋律都在提醒我勇敢向前"),
                new(2, 22.0, 26.8, "慢慢降速練習　抓準換氣與節拍"),
                new(3, 27.2, 32.0, "反覆單句循環　把副歌高音唱穩"),
                new(4, 32.5, 37.2, "錄下自己的聲音　再和原唱比對看看"),
                new(5, 37.8, 42.5, "把這份感動留在每一次開口歌唱"),
            };
        }

        public static string? GetNotesPath(string? mediaPath)
        {
            if (string.IsNullOrWhiteSpace(mediaPath)) return null;
            string? dir = Path.GetDirectoryName(mediaPath);
            string name = Path.GetFileNameWithoutExtension(mediaPath);
            if (string.IsNullOrWhiteSpace(name)) return null;
            return string.IsNullOrEmpty(dir) ? name + ".practice.json" : Path.Combine(dir, name + ".practice.json");
        }

        public static bool SaveNotes(string? mediaPath, PracticeNoteData? data)
        {
            string? notesPath = GetNotesPath(mediaPath);
            if (string.IsNullOrEmpty(notesPath) || data == null)
            {
                return false;
            }

            try
            {
                string? dir = Path.GetDirectoryName(notesPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    return false;
                }

                data.UpdatedAtUtc = DateTime.UtcNow;
                string json = JsonConvert.SerializeObject(data, Formatting.Indented);
                string tmpPath = notesPath + ".tmp";
                File.WriteAllText(tmpPath, json, new UTF8Encoding(false));
                File.Move(tmpPath, notesPath, overwrite: true);
                return true;
            }
            catch
            {
                try
                {
                    string tmpPath = notesPath + ".tmp";
                    if (File.Exists(tmpPath)) File.Delete(tmpPath);
                }
                catch { }
                return false;
            }
        }

        public static PracticeNoteData LoadNotes(string? mediaPath)
        {
            string? notesPath = GetNotesPath(mediaPath);
            if (string.IsNullOrEmpty(notesPath) || !File.Exists(notesPath))
            {
                return new PracticeNoteData();
            }

            try
            {
                string json = File.ReadAllText(notesPath, Encoding.UTF8);
                var loaded = JsonConvert.DeserializeObject<PracticeNoteData>(json);
                if (loaded == null) return new PracticeNoteData();
                loaded.PhraseNotes ??= new Dictionary<int, string>();
                loaded.SongTitle ??= string.Empty;
                loaded.Notes ??= string.Empty;
                return loaded;
            }
            catch
            {
                return new PracticeNoteData();
            }
        }

        private static string CleanAssText(string raw)
        {
            string stripped = AssTagRegex.Replace(raw, string.Empty);
            stripped = stripped
                .Replace(@"\N", " ", StringComparison.Ordinal)
                .Replace(@"\n", " ", StringComparison.Ordinal)
                .Replace(@"\h", " ", StringComparison.Ordinal);
            return NormalizeWhitespace(stripped);
        }

        private static string NormalizeWhitespace(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            return WhitespaceRegex.Replace(text.Trim(), " ");
        }

        private static bool ShouldSkipPhraseText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            if (OnlyNoiseCharsRegex.IsMatch(text)) return true;
            if (CreditLineRegex.IsMatch(text)) return true;
            return false;
        }

        private static bool TryParseAssTimestamp(string raw, out double seconds)
        {
            seconds = 0.0;
            string s = raw.Trim();
            string[] parts = s.Split(':');
            if (parts.Length != 3) return false;

            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours) ||
                !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) ||
                !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double secs))
            {
                return false;
            }

            if (hours < 0 || minutes < 0 || secs < 0) return false;
            seconds = hours * 3600.0 + minutes * 60.0 + secs;
            return true;
        }

        private static bool TryParseLrcTimestamp(Match match, out double seconds)
        {
            seconds = 0.0;
            if (!int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) ||
                !int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int secs))
            {
                return false;
            }

            double fraction = 0.0;
            if (match.Groups[3].Success)
            {
                string fracRaw = match.Groups[3].Value;
                if (int.TryParse(fracRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fracVal))
                {
                    fraction = fracVal / Math.Pow(10, fracRaw.Length);
                }
            }

            seconds = minutes * 60.0 + secs + fraction;
            return true;
        }
    }
}

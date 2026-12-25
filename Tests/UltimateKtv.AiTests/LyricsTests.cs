using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UltimateKtv.AiSidecar.Models;
using UltimateKtv.AiSidecar.Services;
using Xunit;

namespace UltimateKtv.AiTests;

public sealed class LyricsTests
{
    [Fact]
    public void TokenizeForKaraoke_SplitsCjkPerChar_AndEnglishPerWord()
    {
        var tokens = LyricsAligner.TokenizeForKaraoke("周杰倫 Hello World 晴天");
        Assert.Equal(new[] { "周", "杰", "倫", "Hello ", "World ", "晴", "天" }, tokens);
    }

    [Fact]
    public void AlignSyncedLrcWithWhisper_ProducesMonotonicTimestamps()
    {
        var lrcLines = new List<LrcLineEntry>
        {
            new(1000, "故事的小黃花"),
            new(5000, "From the day we were born")
        };

        var whisperWords = new List<WordTimestamp>
        {
            new("故", 1050, 1400),
            new("事", 1400, 1800),
            new("的", 1800, 2100),
            new("小", 2100, 2500),
            new("黃", 2500, 3000),
            new("花", 3000, 3600),
        };

        var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(lrcLines, whisperWords, 10000);
        Assert.Equal(2, aligned.Count);

        foreach (var line in aligned)
        {
            Assert.NotEmpty(line.Words);
            int prevStart = -1;
            int prevEnd = -1;
            foreach (var w in line.Words)
            {
                Assert.True(w.EndMs > w.StartMs, $"Word '{w.Text}' end ({w.EndMs}) must be > start ({w.StartMs})");
                Assert.True(w.StartMs >= prevStart, $"Word '{w.Text}' start ({w.StartMs}) must be >= prevStart ({prevStart})");
                Assert.True(w.EndMs >= prevEnd, $"Word '{w.Text}' end ({w.EndMs}) must be >= prevEnd ({prevEnd})");
                prevStart = w.StartMs;
                prevEnd = w.EndMs;
            }
        }
    }

    [Fact]
    public void AssGenerator_WriteAssIfAllowed_ProtectsExistingFileUnlessForceOverwrite()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "UltimateKtv_AiTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var videoPath = Path.Combine(tempDir, "test_song.mp4");
            var assPath = Path.Combine(tempDir, "test_song.ass");
            const string originalContent = "; hand-crafted user subtitle";
            File.WriteAllText(assPath, originalContent);

            var lines = new List<AlignedLyricLine>
            {
                new(1000, 3000, new[] { new WordTimestamp("測", 1000, 2000), new WordTimestamp("試", 2000, 3000) })
            };

            bool wroteWithoutForce = AssGenerator.WriteAssIfAllowed(videoPath, "測試", lines, isVerified: true, forceOverwrite: false, out var outPath1);
            Assert.False(wroteWithoutForce);
            Assert.Equal(assPath, outPath1);
            Assert.Equal(originalContent, File.ReadAllText(assPath));

            bool wroteWithForce = AssGenerator.WriteAssIfAllowed(videoPath, "測試", lines, isVerified: true, forceOverwrite: true, out var outPath2);
            Assert.True(wroteWithForce);
            Assert.Equal(assPath, outPath2);
            var newContent = File.ReadAllText(assPath);
            Assert.Contains("\\kf", newContent);
            Assert.Contains("微軟正黑體", newContent);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("周杰倫 Jay Chou【晴天 Sunny Day】Official MV (HD 4K)", "周杰倫 Jay Chou")]
    [InlineData("告五人 - 披星戴月的想你 [動態歌詞] | 完整版", "告五人 披星戴月的想你")]
    [InlineData("《稻香》- 周杰倫 (高音質)", "稻香 周杰倫")]
    public void LrclibClient_CleanSearchTitle_RemovesNoise(string raw, string expected)
    {
        var cleaned = LrclibClient.CleanSearchTitle(raw);
        Assert.Equal(expected, cleaned);
    }

    [Fact]
    public void LrclibClient_ParseSyncedLrc_ParsesAndSortsTimestamps()
    {
        const string lrc = """
            [00:10.50]第二句
            [00:02.125]第一句
            """;
        var parsed = LrclibClient.ParseSyncedLrc(lrc);
        Assert.Equal(2, parsed.Count);
        Assert.Equal(2125, parsed[0].TimeMs);
        Assert.Equal("第一句", parsed[0].Text);
        Assert.Equal(10500, parsed[1].TimeMs);
        Assert.Equal("第二句", parsed[1].Text);
    }
}

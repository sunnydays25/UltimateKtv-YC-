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

    [Theory]
    [InlineData("男：屋頂的微風", "male")]
    [InlineData("男:屋頂的微風", "male")]
    [InlineData("(男)屋頂的微風", "male")]
    [InlineData("（男）屋頂的微風", "male")]
    [InlineData("[男]屋頂的微風", "male")]
    [InlineData("【男】屋頂的微風", "male")]
    [InlineData("A：Part A", "male")]
    [InlineData("A: Part A", "male")]
    [InlineData("M: Male part", "male")]
    [InlineData("女：在夢裡遇見你", "female")]
    [InlineData("女:在夢裡遇見你", "female")]
    [InlineData("(女)在夢裡遇見你", "female")]
    [InlineData("（女）在夢裡遇見你", "female")]
    [InlineData("[女]在夢裡遇見你", "female")]
    [InlineData("【女】在夢裡遇見你", "female")]
    [InlineData("B：Part B", "female")]
    [InlineData("B: Part B", "female")]
    [InlineData("F: Female part", "female")]
    [InlineData("合：一起唱這首歌", "duet")]
    [InlineData("合:一起唱這首歌", "duet")]
    [InlineData("合唱：一起唱這首歌", "duet")]
    [InlineData("合唱:一起唱這首歌", "duet")]
    [InlineData("(合)一起唱這首歌", "duet")]
    [InlineData("（合）一起唱這首歌", "duet")]
    [InlineData("[合]一起唱這首歌", "duet")]
    [InlineData("【合】一起唱這首歌", "duet")]
    [InlineData("男女：一起唱這首歌", "duet")]
    [InlineData("All: Sing together", "duet")]
    [InlineData("故事的小黃花", null)]
    public void AssGenerator_DetectDuetRole_IdentifiesAllPrefixes(string lineText, string? expectedRole)
    {
        Assert.Equal(expectedRole, AssGenerator.DetectDuetRole(lineText));
    }

    [Fact]
    public void AssGenerator_BuildAssContent_AssignsDuetStylesAndColors_AndKeepsSoloUnchanged()
    {
        var lrcLines = new List<LrcLineEntry>
        {
            new(1000, "男：在屋頂唱著你的歌"),
            new(5000, "女：在屋頂和我愛的人"),
            new(9000, "合：讓星星點綴成最浪漫的夜晚"),
            new(13000, "一般獨唱歌詞")
        };

        var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(lrcLines, Array.Empty<WordTimestamp>(), 18000);
        var ass = AssGenerator.BuildAssContent("屋頂", aligned, isVerified: true);

        // Verify color definitions in [V4+ Styles]
        Assert.Contains("Style: KtvTopMale,微軟正黑體,92,&H00FFCC55,", ass);
        Assert.Contains("Style: KtvBottomMale,微軟正黑體,92,&H00FFCC55,", ass);
        Assert.Contains("Style: KtvTopFemale,微軟正黑體,92,&H00BB77FF,", ass);
        Assert.Contains("Style: KtvBottomFemale,微軟正黑體,92,&H00BB77FF,", ass);
        Assert.Contains("Style: KtvTopDuet,微軟正黑體,92,&H0000D7FF,", ass);
        Assert.Contains("Style: KtvBottomDuet,微軟正黑體,92,&H0000D7FF,", ass);

        // Verify per-line style assignment (Top/Bottom alternating + role)
        Assert.Contains(",KtvTopMale,,0,0,0,,", ass);
        Assert.Contains(",KtvBottomFemale,,0,0,0,,", ass);
        Assert.Contains(",KtvTopDuet,,0,0,0,,", ass);
        Assert.Contains(",KtvBottom,,0,0,0,,", ass);
    }

    [Fact]
    public void AssGenerator_ExtractDuetSegments_ExtractsRoleTimeline()
    {
        var lrcLines = new List<LrcLineEntry>
        {
            new(1000, "男：第一句"),
            new(4000, "女：第二句"),
            new(7000, "合唱：第三句"),
            new(10000, "無標記獨唱")
        };

        var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(lrcLines, Array.Empty<WordTimestamp>(), 14000);
        var segments = AssGenerator.ExtractDuetSegments(aligned);

        Assert.Equal(3, segments.Count);
        Assert.Equal("male", segments[0].Role);
        Assert.Equal(aligned[0].StartMs, segments[0].StartMs);
        Assert.Equal(aligned[0].EndMs, segments[0].EndMs);

        Assert.Equal("female", segments[1].Role);
        Assert.Equal(aligned[1].StartMs, segments[1].StartMs);
        Assert.Equal(aligned[1].EndMs, segments[1].EndMs);

        Assert.Equal("duet", segments[2].Role);
        Assert.Equal(aligned[2].StartMs, segments[2].StartMs);
        Assert.Equal(aligned[2].EndMs, segments[2].EndMs);
    }

    [Fact]
    public void AssGenerator_NamedSameGenderDuet_DetectsRolesLabelsAndStyles()
    {
        var lrcLines = new List<LrcLineEntry>
        {
            new(500, "作詞：黃明志"),
            new(1000, "黃明志：站在二十樓的窗台吹著風"),
            new(5000, "王雷：人生起起落落就像一場夢"),
            new(9000, "黃明志：別怕跌倒我們再爬起來"),
            new(13000, "王雷：兄弟相挺永遠都不分開"),
            new(17000, "合：二十樓的風景我們一起看")
        };

        var aligned = LyricsAligner.AlignSyncedLrcWithWhisper(lrcLines, Array.Empty<WordTimestamp>(), 22000);
        var duetInfo = AssGenerator.ExtractDuetInfo(aligned);

        Assert.Equal("黃明志", duetInfo.RoleALabel);
        Assert.Equal("王雷", duetInfo.RoleBLabel);
        Assert.Equal(5, duetInfo.Segments.Count);
        Assert.Equal("male", duetInfo.Segments[0].Role);
        Assert.Equal("female", duetInfo.Segments[1].Role);
        Assert.Equal("male", duetInfo.Segments[2].Role);
        Assert.Equal("female", duetInfo.Segments[3].Role);
        Assert.Equal("duet", duetInfo.Segments[4].Role);

        var ass = AssGenerator.BuildAssContent("二十樓", aligned, isVerified: true);
        Assert.Contains(",KtvTop,,0,0,0,,", ass);       // line 0: 作詞：黃明志 (credit excluded)
        Assert.Contains(",KtvBottomMale,,0,0,0,,", ass); // line 1: 黃明志
        Assert.Contains(",KtvTopFemale,,0,0,0,,", ass);  // line 2: 王雷
        Assert.Contains(",KtvBottomDuet,,0,0,0,,", ass); // line 5: 合
    }
}

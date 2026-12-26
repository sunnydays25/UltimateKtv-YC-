using System;
using System.Collections.Generic;
using System.IO;
using UltimateKtv.Playback;
using Xunit;

namespace UltimateKtv.AiTests;

public sealed class PracticeControllerTests
{
    [Fact]
    public void ParseAssPhrases_StripsTags_ConvertsNewlines_SkipsNoiseAndCredits_AndSorts()
    {
        const string ass = """
            [Script Info]
            Title: Test Song
            [Events]
            Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
            Dialogue: 0,0:00:15.50,0:00:19.00,Default,,0,0,0,,{\kf50}第二{\kf80}句\N歌詞
            Dialogue: 0,0:00:01.00,0:00:04.00,Default,,0,0,0,,作詞：測試作者
            Dialogue: 0,0:00:04.50,0:00:06.00,Default,,0,0,0,,{\pos(960,900)}● ● ●
            Dialogue: 0,0:00:06.10,0:00:07.00,Default,,0,0,0,,{\c&H00FFFF&}
            Dialogue: 0,0:00:08.00,0:00:12.25,Default,,0,0,0,,{\fad(200,200)}{\kf40}第一句   唱穩它
            Dialogue: 0,0:00:25.00,0:00:24.00,Default,,0,0,0,,無效時間倒退
            """;

        var phrases = PracticeController.ParseAssPhrases(ass);

        Assert.Equal(2, phrases.Count);
        Assert.Equal(0, phrases[0].Index);
        Assert.Equal(8.0, phrases[0].StartSec, 3);
        Assert.Equal(12.25, phrases[0].EndSec, 3);
        Assert.Equal("第一句 唱穩它", phrases[0].Text);

        Assert.Equal(1, phrases[1].Index);
        Assert.Equal(15.5, phrases[1].StartSec, 3);
        Assert.Equal(19.0, phrases[1].EndSec, 3);
        Assert.Equal("第二句 歌詞", phrases[1].Text);
    }

    [Fact]
    public void ParseLrcPhrases_ComputesEndTimes_SupportsMultiTimestamps_AndDefaultLastDuration()
    {
        const string lrc = """
            [ti:測試曲]
            [ar:測試歌手]
            [00:10.00][00:30.50]副歌重複這一句
            [00:14.250]主歌第二句
            [00:18.00]...
            [00:20.00]作曲：測試
            """;

        var phrases = PracticeController.ParseLrcPhrases(lrc);

        Assert.Equal(3, phrases.Count);
        Assert.Equal(10.0, phrases[0].StartSec, 3);
        Assert.Equal(14.25, phrases[0].EndSec, 3);
        Assert.Equal("副歌重複這一句", phrases[0].Text);

        Assert.Equal(14.25, phrases[1].StartSec, 3);
        Assert.Equal(30.5, phrases[1].EndSec, 3);
        Assert.Equal("主歌第二句", phrases[1].Text);

        Assert.Equal(30.5, phrases[2].StartSec, 3);
        Assert.Equal(34.5, phrases[2].EndSec, 3);
        Assert.Equal("副歌重複這一句", phrases[2].Text);
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(0.75, 0.75)]
    [InlineData(1.0, 1.0)]
    [InlineData(1.25, 1.25)]
    [InlineData(1.5, 1.5)]
    [InlineData(2.0, 2.0)]
    [InlineData(0.1, 0.5)]
    [InlineData(3.5, 2.0)]
    [InlineData(0.8, 0.75)]
    [InlineData(1.38, 1.5)]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    public void ClampSpeed_EnforcesAllowedSpeedSet(double input, double expected)
    {
        Assert.Equal(expected, PracticeController.ClampSpeed(input));
    }

    [Fact]
    public void ShouldLoopBack_RespectsBoundsAndAntiThrashCooldown()
    {
        var ctrl = new PracticeController();
        ctrl.SetPhrases(new[]
        {
            new PracticePhrase(0, 10.0, 14.0, "第一句"),
            new PracticePhrase(1, 14.5, 18.0, "第二句")
        });

        // Loop disabled by default.
        Assert.False(ctrl.ShouldLoopBack(20.0, 100.0, out _));

        ctrl.SetLoopPhrase(0);

        // Inside grace window: should not seek.
        Assert.False(ctrl.ShouldLoopBack(9.7, 100.0, out _));
        Assert.False(ctrl.ShouldLoopBack(12.0, 100.0, out _));
        Assert.False(ctrl.ShouldLoopBack(14.1, 100.0, out _));

        // Past end grace (+0.15s): triggers loop back.
        Assert.True(ctrl.ShouldLoopBack(14.2, 100.0, out double restart1));
        Assert.Equal(10.0, restart1, 3);

        // Immediately again within 0.35s cooldown: prevented (no thrashing).
        Assert.False(ctrl.ShouldLoopBack(14.3, 100.1, out _));

        // After cooldown expires: allowed again.
        Assert.True(ctrl.ShouldLoopBack(14.3, 100.5, out double restart2));
        Assert.Equal(10.0, restart2, 3);

        // Seeked before StartSec - 0.5s: loops back after cooldown.
        Assert.True(ctrl.ShouldLoopBack(9.2, 101.0, out double restart3));
        Assert.Equal(10.0, restart3, 3);

        // Switching to null disables loop cleanly.
        ctrl.SetLoopPhrase(null);
        Assert.False(ctrl.ShouldLoopBack(20.0, 105.0, out _));
    }

    [Fact]
    public void SaveAndLoadNotes_RoundTripsUtf8BesideMedia_AndHandlesCorruptFile()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "UltimateKtv_PracticeTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string mediaPath = Path.Combine(tempDir, "測試歌曲.mp4");
            File.WriteAllText(mediaPath, "dummy");

            var expected = new PracticeNoteData
            {
                SongTitle = "測試歌曲",
                Notes = "副歌高音前要提前換氣，速度 0.75x 多練兩遍！",
                PhraseNotes = new Dictionary<int, string>
                {
                    [0] = "起音放輕",
                    [2] = "注意尾音抖音"
                }
            };

            bool saved = PracticeController.SaveNotes(mediaPath, expected);
            Assert.True(saved);

            string expectedJsonPath = Path.Combine(tempDir, "測試歌曲.practice.json");
            Assert.True(File.Exists(expectedJsonPath));

            var loaded = PracticeController.LoadNotes(mediaPath);
            Assert.Equal("測試歌曲", loaded.SongTitle);
            Assert.Equal(expected.Notes, loaded.Notes);
            Assert.Equal("起音放輕", loaded.PhraseNotes[0]);
            Assert.Equal("注意尾音抖音", loaded.PhraseNotes[2]);
            Assert.True(loaded.UpdatedAtUtc.Year >= 2024);

            // Corrupt JSON falls back cleanly without throwing.
            File.WriteAllText(expectedJsonPath, "{ broken json");
            var fallback = PracticeController.LoadNotes(mediaPath);
            Assert.NotNull(fallback);
            Assert.Equal(string.Empty, fallback.Notes);
            Assert.NotNull(fallback.PhraseNotes);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}

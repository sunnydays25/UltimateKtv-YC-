using System;
using System.Collections.Generic;
using UltimateKtv.Playback;
using Xunit;

namespace UltimateKtv.AiTests;

public sealed class PitchTests
{
    private static float[] GenerateSineWave(double freqHz, int sampleRate, int length, float amplitude = 0.5f)
    {
        var samples = new float[length];
        for (int i = 0; i < length; i++)
        {
            samples[i] = amplitude * (float)Math.Sin(2.0 * Math.PI * freqHz * i / sampleRate);
        }
        return samples;
    }

    private static double CentsError(double detectedHz, double expectedHz)
        => 1200.0 * Math.Log2(detectedHz / expectedHz);

    [Theory]
    [InlineData(440.0)]   // A4
    [InlineData(261.63)]  // C4
    public void YinPitchDetector_SyntheticSineWave_Within5Cents(double expectedHz)
    {
        const int sampleRate = 44100;
        var detector = new YinPitchDetector();
        var frame = GenerateSineWave(expectedHz, sampleRate, YinPitchDetector.DefaultWindowSize);

        var (f0, confidence) = detector.DetectPitch(frame, sampleRate);

        Assert.True(f0 > 0, $"Expected positive F0 for {expectedHz}Hz sine wave");
        Assert.True(confidence >= 0.85, $"Expected high confidence (>=0.85), got {confidence}");
        double cents = Math.Abs(CentsError(f0, expectedHz));
        Assert.True(cents < 5.0, $"F0 error {cents:F2} cents exceeds ±5 cents (detected={f0:F2}Hz, expected={expectedHz:F2}Hz)");
    }

    [Fact]
    public void YinPitchDetector_Silence_ReturnsZero()
    {
        var detector = new YinPitchDetector();
        var silence = new float[YinPitchDetector.DefaultWindowSize];
        var (f0, conf) = detector.DetectPitch(silence, 44100);
        Assert.Equal(0.0, f0);
        Assert.Equal(0.0, conf);
    }

    [Fact]
    public void PitchScorer_FunMode_60To100_Vs_PracticeMode_0To100()
    {
        var scorer = new PitchScorer { LatencyCompensationMs = 0 };
        var reference = new List<PitchSample>();
        for (int t = 0; t < 20; t++)
        {
            reference.Add(new PitchSample(t * 50.0, 440.0, 0.95));
        }
        scorer.LoadReference(reference);

        // Sing off-pitch by 5 semitones (way off)
        double offPitchHz = PitchScorer.TransposeHz(440.0, 5);
        for (int t = 0; t < 20; t++)
        {
            scorer.EvaluateFrame(t * 50.0, offPitchHz, 0.9);
        }

        scorer.Mode = PitchScoringMode.Fun;
        double funOffScore = scorer.GetCurrentScore();
        Assert.InRange(funOffScore, 60.0, 100.0);

        scorer.Mode = PitchScoringMode.Practice;
        double practiceOffScore = scorer.GetCurrentScore();
        Assert.InRange(practiceOffScore, 0.0, 40.0);
        Assert.True(funOffScore > practiceOffScore);

        // Now reset and sing perfectly on pitch
        scorer.ResetScore();
        for (int t = 0; t < 20; t++)
        {
            scorer.EvaluateFrame(t * 50.0, 440.0, 0.95);
        }

        scorer.Mode = PitchScoringMode.Fun;
        Assert.True(scorer.GetCurrentScore() >= 99.0);
        scorer.Mode = PitchScoringMode.Practice;
        Assert.True(scorer.GetCurrentScore() >= 99.0);
    }

    [Fact]
    public void PitchScorer_KeyShiftTransposition_ShiftsReference()
    {
        var scorer = new PitchScorer
        {
            Mode = PitchScoringMode.Practice,
            LatencyCompensationMs = 0,
            KeyShiftSemitones = +2 // +2 semitones above A4 (440Hz -> B4 ~493.88Hz)
        };

        scorer.LoadReference(new[] { new PitchSample(100.0, 440.0, 0.95) });

        double b4Hz = PitchScorer.TransposeHz(440.0, +2);
        var snap = scorer.EvaluateFrame(100.0, b4Hz, 0.95);

        Assert.True(snap.IsOnPitch);
        Assert.True(Math.Abs(snap.CentsError) < 1.0);
    }

    [Fact]
    public void PitchScorer_OctaveEquivalence_TreatsOctaveAsZeroErrorWhenEnabled()
    {
        double errEnabled = PitchScorer.ComputeSignedSemitoneError(220.0, 440.0, allowOctaveEquivalence: true);
        Assert.True(Math.Abs(errEnabled) < 1e-6);

        double errDisabled = PitchScorer.ComputeSignedSemitoneError(220.0, 440.0, allowOctaveEquivalence: false);
        Assert.True(Math.Abs(errDisabled + 12.0) < 1e-6);
    }

    [Fact]
    public void PitchScorer_BriefSpeechBurst_DoesNotJumpTo100()
    {
        var scorer = new PitchScorer
        {
            Mode = PitchScoringMode.Fun,
            LatencyCompensationMs = 0
        };
        var reference = new List<PitchSample>();
        for (int i = 0; i < 400; i++)
        {
            reference.Add(new PitchSample(i * 50.0, 440.0, 0.95));
        }
        scorer.LoadReference(reference);

        // 8 frames of unstable/spoken pitch jumps
        double[] semitoneOffsets = { 0.0, 4.5, -3.5, 5.0, -4.0, 3.5, -5.0, 4.0 };
        LiveScoreSnapshot snap = default!;
        for (int i = 0; i < semitoneOffsets.Length; i++)
        {
            double spokenHz = PitchScorer.TransposeHz(440.0, (int)Math.Round(semitoneOffsets[i]));
            snap = scorer.EvaluateFrame(i * 50.0, spokenHz, 0.85);
        }

        // Followed by silence
        for (int i = semitoneOffsets.Length; i < semitoneOffsets.Length + 10; i++)
        {
            snap = scorer.EvaluateFrame(i * 50.0, 0.0, 0.0);
        }

        Assert.True(!snap.HasStartedSinging || snap.CurrentScore < 76.0,
            $"Expected brief speech burst not to inflate live score, got HasStartedSinging={snap.HasStartedSinging}, CurrentScore={snap.CurrentScore}");
        Assert.True(scorer.GetFinalScore() < 70.0,
            $"Expected final score < 70 after brief speech burst, got {scorer.GetFinalScore()}");
    }

    [Fact]
    public void PitchScorer_LiveScore_RisesOnGoodSinging_AndDropsOnOffPitchOrSilence()
    {
        var scorer = new PitchScorer
        {
            Mode = PitchScoringMode.Fun,
            LatencyCompensationMs = 0
        };
        var reference = new List<PitchSample>();
        for (int i = 0; i < 200; i++)
        {
            reference.Add(new PitchSample(i * 50.0, 440.0, 0.95));
        }
        scorer.LoadReference(reference);

        // 50 frames on-pitch
        LiveScoreSnapshot afterGood = default!;
        for (int i = 0; i < 50; i++)
        {
            afterGood = scorer.EvaluateFrame(i * 50.0, 440.0, 0.95);
        }
        Assert.True(afterGood.CurrentScore > 84.0,
            $"Expected live score > 84 after 50 on-pitch frames, got {afterGood.CurrentScore}");

        // 12 frames +4 semitones off-pitch
        double offPitchHz = PitchScorer.TransposeHz(440.0, 4);
        LiveScoreSnapshot afterOffPitch = default!;
        for (int i = 50; i < 62; i++)
        {
            afterOffPitch = scorer.EvaluateFrame(i * 50.0, offPitchHz, 0.90);
        }
        Assert.True(afterGood.CurrentScore - afterOffPitch.CurrentScore >= 10.0,
            $"Expected live score to drop >= 10 pts on off-pitch singing (was {afterGood.CurrentScore}, now {afterOffPitch.CurrentScore})");

        // 30 silent vocal frames
        LiveScoreSnapshot afterSilence = default!;
        for (int i = 62; i < 92; i++)
        {
            afterSilence = scorer.EvaluateFrame(i * 50.0, 0.0, 0.0);
        }
        Assert.True(afterSilence.CurrentScore < afterOffPitch.CurrentScore,
            $"Expected live score to drop further during silence (was {afterOffPitch.CurrentScore}, now {afterSilence.CurrentScore})");
    }

    [Fact]
    public void PitchScorer_RatingBurst_ClearsOnSilenceAndRespectsCooldown()
    {
        var scorer = new PitchScorer
        {
            Mode = PitchScoringMode.Fun,
            LatencyCompensationMs = 0
        };
        var reference = new List<PitchSample>();
        for (int i = 0; i < 20; i++)
        {
            reference.Add(new PitchSample(i * 50.0, 440.0, 0.95));
        }
        scorer.LoadReference(reference);

        var snap0 = scorer.EvaluateFrame(0.0, 440.0, 0.95);
        var snap1 = scorer.EvaluateFrame(50.0, 440.0, 0.95);
        var snap2 = scorer.EvaluateFrame(100.0, 440.0, 0.95);

        Assert.Equal(0, snap0.RatingEventId);
        Assert.Equal(0, snap1.RatingEventId);
        Assert.Equal(1, snap2.RatingEventId);
        Assert.Equal("PERFECT!!", snap2.RatingTag);

        // Next frame within 100ms respects cooldown and keeps RatingEventId == 1
        var snap3 = scorer.EvaluateFrame(150.0, 440.0, 0.95);
        Assert.Equal(1, snap3.RatingEventId);

        // Silent frame clears RatingTag
        var snapSilent = scorer.EvaluateFrame(200.0, 0.0, 0.0);
        Assert.Equal("", snapSilent.RatingTag);
    }

    [Fact]
    public void PitchScorer_WholeSongFinalScore_PenalizesLowCoverage()
    {
        var reference = new List<PitchSample>();
        for (int i = 0; i < 300; i++)
        {
            reference.Add(new PitchSample(i * 50.0, 440.0, 0.95));
        }

        // Low coverage: 15 voiced frames (5%)
        var lowScorer = new PitchScorer
        {
            Mode = PitchScoringMode.Fun,
            LatencyCompensationMs = 0
        };
        lowScorer.LoadReference(reference);
        for (int i = 0; i < 300; i++)
        {
            if (i < 15) lowScorer.EvaluateFrame(i * 50.0, 440.0, 0.95);
            else lowScorer.EvaluateFrame(i * 50.0, 0.0, 0.0);
        }
        Assert.True(lowScorer.GetFinalScore() < 72.0,
            $"Expected low-coverage final score < 72, got {lowScorer.GetFinalScore()}");

        // High coverage: 250 voiced frames (83%)
        var highScorer = new PitchScorer
        {
            Mode = PitchScoringMode.Fun,
            LatencyCompensationMs = 0
        };
        highScorer.LoadReference(reference);
        for (int i = 0; i < 300; i++)
        {
            if (i < 250) highScorer.EvaluateFrame(i * 50.0, 440.0, 0.95);
            else highScorer.EvaluateFrame(i * 50.0, 0.0, 0.0);
        }
        Assert.True(highScorer.GetFinalScore() >= 95.0,
            $"Expected high-coverage final score >= 95, got {highScorer.GetFinalScore()}");
    }
}

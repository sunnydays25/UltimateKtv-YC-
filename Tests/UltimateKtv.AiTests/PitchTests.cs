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
}

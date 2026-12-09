// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// madmom's online beat tracker on the real model: the activation the C# gives for a test signal equals the Python's (which equals
/// madmom's), and the follower finds the beat in synthetic drums. They run when <c>madmom-beats.json</c> has been fetched
/// (<c>models/fetch-models.ps1</c>, once the release is published) and are skipped otherwise.
/// </summary>
public class MadmomBeatFollowerTests
{
    private const int Rate = 22050;

    private static BeatModel? TryLoad(out string reason)
    {
        string? path = ModelLocator.TryFindBeatModel(out reason);
        return path is null ? null : BeatModel.Load(path);
    }

    private static void Feed(MadmomBeatFollower follower, float[] audio, int piece = 8192)
    {
        for (int i = 0; i < audio.Length; i += piece)
        {
            follower.Add(audio.AsSpan(i, Math.Min(piece, audio.Length - i)), (_, _) => { });
        }
    }

    /// <summary>The distance in seconds of a sample from the nearest kick of a pattern with a kick on every beat, the first at 0.</summary>
    private static double DistanceToKick(double sample, double bpm)
    {
        double beat = 60.0 / bpm;
        double seconds = sample / Rate;
        return Math.Abs(seconds - (Math.Round(seconds / beat) * beat));
    }

    [Fact]
    public void TheActivation_EqualsThePythons_ForTheTestSignal()
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        JsonElement fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "beat-activation.json"))).RootElement;
        var frontEnd = new BeatFrontEnd(model!.Bands);
        var networks = new BeatNetworks(model.Networks);
        var activation = new List<float>();

        frontEnd.Add(BeatFrontEndTests.TestSignal(fixture.GetProperty("seconds").GetDouble(), fixture.GetProperty("period").GetDouble()), (_,
            features) => activation.Add(networks.Step(features)));

        Assert.Equal(fixture.GetProperty("frames").GetInt32(), activation.Count);
        foreach (JsonElement expected in fixture.GetProperty("checked").EnumerateArray())
        {
            Assert.Equal(expected.GetProperty("activation").GetDouble(), activation[expected.GetProperty("frame").GetInt32()], 2e-3);
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(120)]
    [InlineData(128)]
    [InlineData(174)]
    public void FourOnTheFloor_IsFoundOnTheKicks_AfterTheFirstSeconds_InTheRangeRoundTheTempoShown(int bpm)
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        var follower = new MadmomBeatFollower(model!);
        // what the app gives it: the tempo it shows, 15 % either side. At the full range the open hats on the off-beats make 90 BPM read as 181.
        follower.SetRange(bpm * 0.85, bpm * 1.15);
        Feed(follower, DrumFixtures.Render(DrumFixtures.FourOnTheFloor, bpm, Rate, 16));

        BeatPrediction prediction = follower.Prediction;

        Assert.NotEmpty(prediction.BeatSamples);
        Assert.InRange(prediction.TempoBpm, bpm * 0.97, bpm * 1.03);
        // A bar of 0.8 fits the PLP's pulse, not this. The tracker's beats fall on whole frames of 10 ms, which are 3 % of a beat at 174 BPM,
        // and the stability is how steady the last four intervals were (0.78 there).
        Assert.True(prediction.Stability > 0.7, $"stability {prediction.Stability}");
        Assert.All(prediction.BeatSamples, sample => Assert.True(DistanceToKick(sample, bpm) < 0.03,
            $"{sample / Rate:F3} s is {DistanceToKick(sample, bpm) * 1000:F0} ms from a kick"));
    }

    [Fact]
    public void WhenTheTempoChangesHalfway_TheBeatsFollowWithinFourBeats()
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        var follower = new MadmomBeatFollower(model!);
        float[] slow = DrumFixtures.Render(DrumFixtures.Metronome, 100, Rate, 14);
        float[] fast = DrumFixtures.Render(DrumFixtures.Metronome, 140, Rate, 14);

        Feed(follower, slow);
        Feed(follower, fast);

        BeatPrediction prediction = follower.Prediction;
        Assert.NotEmpty(prediction.BeatSamples);
        Assert.InRange(prediction.TempoBpm, 133, 147);
    }

    [Fact]
    public void ASineHeldForSeconds_GivesNoPulse()
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        var follower = new MadmomBeatFollower(model!);

        Feed(follower, ToneFixtures.Sine(220f, Rate, seconds: 15));

        BeatPrediction prediction = follower.Prediction;
        Assert.True(prediction.BeatSamples.Count == 0 || prediction.Stability < 0.5,
            $"{prediction.BeatSamples.Count} beats, stability {prediction.Stability}");
    }

    [Fact]
    public void AReset_ClearsThePulse_AndTheRangeFollowsTheTempoGiven()
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        var follower = new MadmomBeatFollower(model!);
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 128, Rate, 14);
        Feed(follower, audio);
        Assert.NotEmpty(follower.Prediction.BeatSamples);

        follower.Reset();
        Assert.Empty(follower.Prediction.BeatSamples);
        follower.SetRange(110, 150);
        Feed(follower, audio);

        Assert.InRange(follower.Prediction.TempoBpm, 110, 150);
    }

    [Fact]
    public void WhatIsGivenInPieces_IsWhatIsGivenWhole()
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 120, Rate, 10);
        var whole = new MadmomBeatFollower(model!);
        var pieces = new MadmomBeatFollower(model!);

        Feed(whole, audio, piece: audio.Length);
        Feed(pieces, audio, piece: 997);

        Assert.Equal(whole.Prediction.BeatSamples, pieces.Prediction.BeatSamples);
        Assert.Equal(whole.Prediction.Stability, pieces.Prediction.Stability);
    }

    [Fact]
    public void ThroughLivePulse_TheBeatsAreOnTheCapturesClock_OnTheKicks()
    {
        const long TicksPerSecond = 10_000_000;
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 128, Rate, 16);
        var buffer = new ListeningBuffer(Rate, 20);
        long start = 500 * TicksPerSecond;
        int block = Rate / 100;
        for (int i = 0, now = 0; i < audio.Length; i += block)
        {
            now += 10;
            buffer.Append(audio.AsSpan(i, Math.Min(block, audio.Length - i)), now, start + ((long)i * TicksPerSecond / Rate));
        }

        var pulse = new LivePulse(buffer, new MadmomBeatFollower(model!));
        pulse.SetRange(128 * 0.85, 128 * 1.15);

        PulseState state = pulse.Advance();

        Assert.True(state.HasPulse);
        Assert.InRange(state.PeriodSeconds, 60.0 / 128 * 0.97, 60.0 / 128 * 1.03);
        Assert.All(state.BeatTicks, ticks =>
        {
            // The pulse started six seconds before the end: its beats are on the clock of the samples, whose time 0 is the start of the audio.
            double seconds = (ticks - start) / (double)TicksPerSecond;
            double beat = 60.0 / 128;
            Assert.True(Math.Abs(seconds - (Math.Round(seconds / beat) * beat)) < 0.03, $"{seconds:F3} s is not on a kick");
        });
    }

    [Fact]
    public void ItGivesTheOnsetsOfTheTempoFlux_AsTheOnsetFollowerDoes()
    {
        BeatModel? model = TryLoad(out string reason);
        Assert.SkipWhen(model is null, reason);
        float[] audio = DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 4);
        var beat = new MadmomBeatFollower(model!);
        var plain = new OnsetFollower(Rate);
        var fromBeat = new List<(long, double)>();
        var fromPlain = new List<(long, double)>();

        beat.Add(audio, (index, onset) => fromBeat.Add((index, onset)));
        plain.Add(audio, (index, onset) => fromPlain.Add((index, onset)));

        Assert.Equal(fromPlain, fromBeat);
    }
}

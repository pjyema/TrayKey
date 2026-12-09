// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The stage between a microphone and the buffer: what is not sound is gated, sound is brought to a music level, at a limited speed, and
/// none of it depends on how the audio is split into blocks. The gate and the gain are tested here without the room's floor.</summary>
public class MicrophoneLevelTests
{
    private const int Rate = 22050;
    private const int Frame = Rate / 100;

    /// <summary>The stage with only its gate and its gain: these tests use steady tones, which the room's floor (tested apart) takes for a
    /// room.</summary>
    private static readonly MicrophoneLevelOptions GateOnly = new() { RoomFloorEnabled = false, SustainSeconds = 0 };

    /// <summary>The same with a wait: sound must last two seconds before it is music.</summary>
    private static readonly MicrophoneLevelOptions Waiting = GateOnly with { SustainSeconds = 2 };

    /// <summary>A sine at <paramref name="db"/> dBFS RMS.</summary>
    private static float[] Tone(double db, double seconds, double hz = 220)
    {
        double amplitude = Math.Pow(10, db / 20) * Math.Sqrt(2);
        return [.. Enumerable.Range(0, (int)(seconds * Rate)).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / Rate)))];
    }

    private static double RmsDb(ReadOnlySpan<float> samples) => 20 * Math.Log10(SignalLevel.Rms(samples));

    private static float[] Through(MicrophoneLevel stage, float[] audio, int block = Frame)
    {
        var heard = new List<float>();
        for (int at = 0; at < audio.Length; at += block)
        {
            heard.AddRange(stage.Process(audio.AsSpan(at, Math.Min(block, audio.Length - at))));
        }

        return [.. heard];
    }

    [Fact]
    public void ARoomBelowTheGate_ComesOutAsZeros_AndTheGainStaysWhereItWas()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);

        float[] heard = Through(stage, Tone(-85, 5));

        Assert.All(heard, sample => Assert.Equal(0f, sample));
        Assert.Equal(5 * Rate - (5 * Rate % Frame), heard.Length);
        Assert.Equal(0, stage.GainDb);
        Assert.False(stage.IsMusic);
    }

    [Fact]
    public void TheFirstFrameOfSoundAfterAQuietRoom_PassesAtOnce()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        Through(stage, Tone(-85, 2));

        ReadOnlySpan<float> first = stage.Process(Tone(-50, 0.01));

        Assert.True(stage.IsMusic);
        Assert.True(SignalLevel.Rms(first) > 0, "the first frame of sound was not held back");
    }

    [Fact]
    public void ADipBelowTheGateOfOneAndAHalfSeconds_Passes_AndOneOfTwoAndAHalfIsGated()
    {
        var short1 = new MicrophoneLevel(Rate, GateOnly);
        float[] withShortDip = Through(short1, [.. Tone(-40, 3), .. Tone(-85, 1.5), .. Tone(-40, 1)]);
        var long1 = new MicrophoneLevel(Rate, GateOnly);
        float[] withLongDip = Through(long1, [.. Tone(-40, 3), .. Tone(-85, 2.5), .. Tone(-40, 1)]);

        // the dip runs from 3 s to 4.5 s (short) and to 5.5 s (long)
        ReadOnlySpan<float> shortDip = withShortDip.AsSpan(3 * Rate, (int)(1.5 * Rate) - Frame);
        ReadOnlySpan<float> longDip = withLongDip.AsSpan(3 * Rate, (int)(2.5 * Rate) - Frame);
        Assert.True(SignalLevel.Rms(shortDip) > 0, "a rest of 1.5 s keeps its place in the music");
        Assert.True(SignalLevel.Rms(longDip[..(int)(1.9 * Rate)]) > 0, "the first two seconds of a longer one pass too");
        Assert.Equal(0f, SignalLevel.Rms(longDip[(int)(2.1 * Rate)..]));
    }

    [Fact]
    public void WithASustain_SoundThatEndsSoonerIsNeverHeard()
    {
        var stage = new MicrophoneLevel(Rate, Waiting);

        float[] heard = Through(stage, [.. Tone(-85, 1), .. Tone(-40, 1.5), .. Tone(-85, 5), .. Tone(-40, 1.5), .. Tone(-85, 2)]);

        Assert.All(heard, sample => Assert.Equal(0f, sample));
        Assert.False(stage.IsMusic);
        Assert.Equal(0, stage.GainDb);
    }

    [Fact]
    public void WithASustain_SoundIsHeardFromTheMomentItHasLastedThatLong()
    {
        var stage = new MicrophoneLevel(Rate, Waiting);

        float[] heard = Through(stage, [.. Tone(-85, 1), .. Tone(-40, 5)]);

        // the sound starts at 1 s, so it is music from 3 s
        Assert.Equal(0f, SignalLevel.Rms(heard.AsSpan(Rate, (int)(1.9 * Rate))));
        Assert.True(SignalLevel.Rms(heard.AsSpan((int)(3.1 * Rate), Rate)) > 0);
        Assert.True(stage.IsMusic);
    }

    [Fact]
    public void WithASustain_AGapOfHalfASecondOrLess_DoesNotRestartTheWait_AndALongerOneDoes()
    {
        float[] shortGap = Through(new MicrophoneLevel(Rate, Waiting), [.. Tone(-40, 1.5), .. Tone(-85, 0.4), .. Tone(-40, 1.5)]);
        float[] longGap = Through(new MicrophoneLevel(Rate, Waiting), [.. Tone(-40, 1.5), .. Tone(-85, 0.7), .. Tone(-40, 1.5)]);

        // the sound has lasted 2 s, gaps not counted, at 2.4 s
        Assert.Equal(0f, SignalLevel.Rms(shortGap.AsSpan(0, (int)(2.3 * Rate))));
        Assert.True(SignalLevel.Rms(shortGap.AsSpan((int)(2.6 * Rate), (int)(0.6 * Rate))) > 0);
        Assert.All(longGap, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void WithASustain_OnceHeard_ARestWithinTheHangoverNeedsNoNewWait_ButALongerOneDoes()
    {
        float[] shortRest = Through(new MicrophoneLevel(Rate, Waiting), [.. Tone(-40, 4), .. Tone(-85, 1.5), .. Tone(-40, 0.6)]);
        float[] longRest = Through(new MicrophoneLevel(Rate, Waiting), [.. Tone(-40, 4), .. Tone(-85, 2.6), .. Tone(-40, 1.5)]);

        Assert.True(SignalLevel.Rms(shortRest.AsSpan((int)(5.7 * Rate), (int)(0.3 * Rate))) > 0, "music that comes back after a rest is still music");
        Assert.Equal(0f, SignalLevel.Rms(longRest.AsSpan((int)(6.7 * Rate), (int)(1.3 * Rate))));
    }

    [Fact]
    public void ASampleThatIsNotANumber_NeverReachesTheBuffer_EvenWhileTheMusicIsStillHeld()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        float[] glitch = Tone(-40, 1);
        glitch[(Rate / 2) + 5] = float.NaN;
        glitch[(Rate / 2) + 6] = float.PositiveInfinity;
        glitch[(Rate / 2) + 7] = float.NegativeInfinity;

        float[] heard = Through(stage, [.. Tone(-40, 3), .. glitch, .. Tone(-40, 1)]);

        Assert.All(heard, sample => Assert.True(float.IsFinite(sample)));
        Assert.True(stage.IsMusic);
        Assert.True(SignalLevel.Rms(heard.AsSpan(4 * Rate, Rate / 2)) > 0, "the music goes on after the glitch");
    }

    [Fact]
    public void TheGain_StaysFromZeroToForty_AndMovesNoFasterThanItsLimits()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        float[] audio = Tone(-50, 10);
        double previous = 0;
        double fastest = 0;
        double fastestAfterTheFirstSecond = 0;

        for (int at = 0; at < audio.Length; at += Frame)
        {
            stage.Process(audio.AsSpan(at, Math.Min(Frame, audio.Length - at)));
            Assert.InRange(stage.GainDb, 0, 40);
            double step = Math.Abs(stage.GainDb - previous) / (Frame / (double)Rate);
            fastest = Math.Max(fastest, step);
            if (at > Rate + (2 * Frame))
            {
                fastestAfterTheFirstSecond = Math.Max(fastestAfterTheFirstSecond, step);
            }

            previous = stage.GainDb;
        }

        Assert.True(fastest <= 30.01, $"the gain moved {fastest:F2} dB a second");
        Assert.True(fastestAfterTheFirstSecond <= 3.01, $"after the first second the gain moved {fastestAfterTheFirstSecond:F2} dB a second");
    }

    [Fact]
    public void TheMostItAmplifies_IsForty_SoAHissAtTheGateIsNeverLiftedToMusic()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);

        float[] heard = Through(stage, Tone(-70, 30));

        Assert.Equal(40, stage.GainDb, 0.05);
        Assert.Equal(-30, RmsDb(heard.AsSpan(^Rate..)), 0.5);       // -70 plus 40: no more than that
    }

    [Fact]
    public void LoudMusic_IsNeverMadeQuieter()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        float[] audio = Tone(-8, 10);

        float[] heard = Through(stage, audio);

        Assert.Equal(0, stage.GainDb);
        Assert.Equal(RmsDb(audio.AsSpan(..heard.Length)), RmsDb(heard), 0.01);
    }

    [Fact]
    public void ASteadyToneOfMinus50_SettlesAtTheTarget_WithinTwentySeconds()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);

        float[] heard = Through(stage, Tone(-50, 20));

        double settled = RmsDb(heard.AsSpan(^Rate..));
        Assert.Equal(new MicrophoneLevelOptions().TargetDb, settled, 1.0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(441)]
    [InlineData(4410)]
    public void TheSameAudioGivesTheSameOutput_HoweverItIsSplitIntoBlocks(int block)
    {
        float[] audio = [.. Tone(-85, 1), .. Tone(-55, 4), .. Tone(-85, 3), .. Tone(-35, 3)];
        float[] reference = Through(new MicrophoneLevel(Rate, GateOnly), audio, Frame);

        float[] split = Through(new MicrophoneLevel(Rate, GateOnly), audio, block);

        Assert.Equal(reference.Length, split.Length);
        for (int i = 0; i < reference.Length; i++)
        {
            Assert.Equal(reference[i], split[i], 1e-6f);
        }
    }

    [Fact]
    public void TheNextSongStartsAtTheGainTheLastOneEndedWith()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        Through(stage, [.. Tone(-50, 10), .. Tone(-85, 5)]);
        double endedWith = stage.GainDb;

        stage.Process(Tone(-50, 0.01));

        Assert.True(endedWith > 25, "the first song raised it");
        Assert.Equal(endedWith, stage.GainDb, 0.5);
    }

    [Fact]
    public void WhatIsHeldBack_IsStampedAsTheEarlierMomentItWasRecorded()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        long start = 5 * TimeSpan.TicksPerSecond;

        // 100 samples are held back; the next block of 220 completes the frame, and its first sample is the held ones' first
        stage.Process(Tone(-40, 100.5 / Rate), start, out long? first);
        Assert.Equal(start, first);
        Assert.Equal(100, stage.PendingSamples);

        ReadOnlySpan<float> heard = stage.Process(Tone(-40, 0.01), start + (100 * TimeSpan.TicksPerSecond / Rate), out first);

        Assert.Equal(start, first);
        Assert.Equal(Frame, heard.Length);
        Assert.Equal(100, stage.PendingSamples);
    }

    [Fact]
    public void ABlockWithNoTime_GivesNoTime()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);

        stage.Process(Tone(-40, 100.5 / Rate), null, out long? first);

        Assert.Null(first);
    }

    [Fact]
    public void AFrameOfGarbageFromTheDriver_DoesNotLeaveTheGainUndefinedForTheRestOfTheSession()
    {
        var stage = new MicrophoneLevel(Rate, GateOnly);
        float[] garbage = [.. Enumerable.Repeat(float.PositiveInfinity, Frame)];

        Through(stage, [.. Tone(-50, 3), .. garbage, .. Tone(-50, 3)]);

        Assert.True(double.IsFinite(stage.GainDb), "one frame of infinities left the gain not a number");
    }

    [Fact]
    public void TheGateAndTheTargetCanBeSet()
    {
        var stage = new MicrophoneLevel(Rate, new MicrophoneLevelOptions { GateDb = -60, TargetDb = -12, RoomFloorEnabled = false });

        float[] quiet = Through(stage, Tone(-65, 3));
        float[] music = Through(stage, Tone(-45, 20));

        Assert.All(quiet, sample => Assert.Equal(0f, sample));       // under a gate of -60
        Assert.Equal(-12, RmsDb(music.AsSpan(^Rate..)), 1.0);
    }
}

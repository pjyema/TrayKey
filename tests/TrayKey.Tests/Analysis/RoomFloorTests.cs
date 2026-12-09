// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The room's floor: steady sound at any level is the room and never exceeds its own floor, music that changes from note to note does,
/// and the answer does not depend on how the audio was cut into blocks.</summary>
public class RoomFloorTests
{
    private const int Rate = 22050;

    private static readonly double[][] Chords =
    [
        [220.0, 261.63, 329.63],
        [196.0, 246.94, 293.66],
        [174.61, 220.0, 261.63],
        [164.81, 207.65, 246.94],
    ];

    /// <summary>Steady room sound at <paramref name="db"/> dBFS RMS: low-passed noise (a fan, a hiss) and a mains hum with a harmonic.</summary>
    internal static float[] Room(double db, double seconds, int seed = 1, double hiss = 1.0)
    {
        var random = new Random(seed);
        int count = (int)(seconds * Rate);
        var samples = new double[count];
        double low = 0;
        for (int i = 0; i < count; i++)
        {
            double white = (random.NextDouble() * 2) - 1;
            low += 0.2 * (white - low);
            double hum = (0.3 * Math.Sin(2 * Math.PI * 120 * i / Rate)) + (0.15 * Math.Sin(2 * Math.PI * 240 * i / Rate));
            samples[i] = (hiss * ((0.7 * low) + (0.1 * white))) + hum;
        }

        return Scaled(samples, db);
    }

    /// <summary>Music: the three notes of a chord, each with its first six harmonics (a real note is never a bare sine, and the share of the band
    /// it stands over matters to the stage), a new chord every half second, at <paramref name="db"/> dBFS RMS.</summary>
    internal static float[] Music(double db, double seconds)
    {
        int count = (int)(seconds * Rate);
        var samples = new double[count];
        for (int i = 0; i < count; i++)
        {
            double[] chord = Chords[(int)(i / (0.5 * Rate)) % Chords.Length];
            foreach (double hz in chord)
            {
                for (int harmonic = 1; harmonic <= 6; harmonic++)
                {
                    samples[i] += Math.Sin(2 * Math.PI * hz * harmonic * i / Rate) / harmonic;
                }
            }
        }

        return Scaled(samples, db);
    }

    internal static float[] Mixed(float[] one, float[] other, int otherStart)
    {
        float[] mixed = [.. one];
        for (int i = 0; i < other.Length && otherStart + i < mixed.Length; i++)
        {
            mixed[otherStart + i] += other[i];
        }

        return mixed;
    }

    private static float[] Scaled(double[] samples, double db)
    {
        double rms = Math.Sqrt(samples.Average(sample => sample * sample));
        double gain = Math.Pow(10, db / 20) / rms;
        return [.. samples.Select(sample => (float)(sample * gain))];
    }

    private static List<bool> Flags(RoomFloor floor, float[] audio, int block)
    {
        var flags = new List<bool>();
        for (int at = 0; at < audio.Length; at += block)
        {
            floor.Add(audio.AsSpan(at, Math.Min(block, audio.Length - at)));
            flags.Add(floor.IsAbove);
        }

        return flags;
    }

    [Theory]
    [InlineData(-45, 1)]
    [InlineData(-55, 2)]
    [InlineData(-62, 3)]
    [InlineData(-75, 4)]
    public void SteadyRoomSound_NeverExceedsItsOwnFloor_Whatever_ItsLevel(double db, int seed)
    {
        var floor = new RoomFloor(Rate);
        float[] room = Room(db, 30, seed);

        List<bool> flags = Flags(floor, room, block: 1024);

        Assert.DoesNotContain(true, flags);
    }

    [Fact]
    public void MusicTenDecibelsAboveTheRoom_IsAboveItsFloor_WithinASecondOfStarting()
    {
        var floor = new RoomFloor(Rate);
        float[] room = Room(-55, 20);
        float[] audio = Mixed(room, Music(-45, 10), otherStart: 10 * Rate);
        int block = 441;

        List<bool> flags = Flags(floor, audio, block);

        int blocksPerSecond = Rate / block;
        Assert.DoesNotContain(true, flags.Take(10 * blocksPerSecond));       // the room alone first
        Assert.Contains(true, flags.Skip(10 * blocksPerSecond).Take(blocksPerSecond));
        List<bool> whilePlaying = [.. flags.Skip(11 * blocksPerSecond)];
        Assert.True(whilePlaying.Count(flag => flag) >= 0.9 * whilePlaying.Count, "and it stays above while it plays");
    }

    [Fact]
    public void ItSaysNothingInItsFirstSecond_EvenForLoudMusic()
    {
        var floor = new RoomFloor(Rate);

        List<bool> flags = Flags(floor, Music(-20, 1), block: 441);

        Assert.DoesNotContain(true, flags);
    }

    [Fact]
    public void ASteadyToneThatNeverChanges_BecomesTheRoom_AndOneThatChangesPitchDoesNot()
    {
        float[] steady = Mixed(Room(-60, 20), Music(-40, 20).Select((_, _) => 0f).ToArray(), 0);
        for (int i = 0; i < steady.Length; i++)
        {
            steady[i] += (float)(0.01 * Math.Sin(2 * Math.PI * 440 * i / Rate));
        }

        var floor = new RoomFloor(Rate);
        List<bool> flags = Flags(floor, steady, block: 441);
        int perSecond = Rate / 441;
        Assert.DoesNotContain(true, flags.Skip(8 * perSecond));

        var moving = new RoomFloor(Rate);
        float[] glide = Mixed(Room(-60, 20), Music(-40, 20), 0);
        List<bool> movingFlags = Flags(moving, glide, block: 441);
        Assert.True(movingFlags.Skip(8 * perSecond).Count(flag => flag) > 0.9 * movingFlags.Skip(8 * perSecond).Count());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(441)]
    [InlineData(4410)]
    public void TheAnswer_DoesNotDependOnHowTheAudioIsCutIntoBlocks(int block)
    {
        float[] audio = Mixed(Room(-55, 14), Music(-45, 6), otherStart: 8 * Rate);
        var reference = new RoomFloor(Rate);
        var other = new RoomFloor(Rate);
        var referenceShares = new List<double>();
        var otherShares = new List<double>();
        for (int at = 0; at + 4410 <= audio.Length; at += 4410)
        {
            reference.Add(audio.AsSpan(at, 4410));
            referenceShares.Add(reference.MeanShare);
            for (int part = 0; part < 4410; part += block)
            {
                other.Add(audio.AsSpan(at + part, Math.Min(block, 4410 - part)));
            }

            otherShares.Add(other.MeanShare);
        }

        Assert.Equal(referenceShares, otherShares);
    }

    [Fact]
    public void ASampleThatIsNotANumber_PoisonsNothing()
    {
        var floor = new RoomFloor(Rate);
        float[] audio = Mixed(Room(-55, 12), Music(-45, 4), otherStart: 8 * Rate);
        audio[3 * Rate] = float.NaN;
        audio[5 * Rate] = float.PositiveInfinity;

        List<bool> flags = Flags(floor, audio, block: 441);

        Assert.True(double.IsFinite(floor.Share));
        Assert.True(double.IsFinite(floor.MeanShare));
        Assert.Contains(true, flags.Skip(8 * (Rate / 441)));
    }

    [Fact]
    public void TheMarginAndTheShareAreTheOptions()
    {
        float[] audio = Mixed(Room(-55, 14), Music(-50, 6), otherStart: 8 * Rate);       // five decibels over the room
        var strict = new RoomFloor(Rate, new MicrophoneLevelOptions { AboveFloorDb = 25 });
        var plain = new RoomFloor(Rate);

        Assert.DoesNotContain(true, Flags(strict, audio, block: 441).Skip(9 * (Rate / 441)));
        Assert.Contains(true, Flags(plain, audio, block: 441).Skip(9 * (Rate / 441)));
    }
}

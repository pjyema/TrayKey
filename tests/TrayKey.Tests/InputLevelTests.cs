// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>The level of a microphone's last second: whole-second RMS, peak, and the spread of its 10 ms blocks, in dBFS.</summary>
public class InputLevelTests
{
    private const int Rate = 1000;

    private static float[] Tone(double amplitude, int samples) =>
        [.. Enumerable.Range(0, samples).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * 50 * i / Rate)))];

    [Fact]
    public void BeforeAnythingHasBeenHeard_TheLevelIsTheFloor()
    {
        Assert.Equal(LevelReading.Silence, new InputLevel(Rate).Snapshot());
    }

    [Fact]
    public void ASineOfAmplitudeOneHalf_IsMinus9DbRms_AndMinus6DbPeak()
    {
        var level = new InputLevel(Rate);
        level.Add(Tone(0.5, Rate));

        LevelReading reading = level.Snapshot();

        Assert.Equal(-9.03, reading.RmsDb, 0.15);
        Assert.Equal(-6.02, reading.PeakDb, 0.2);
    }

    [Fact]
    public void ExactZeros_ReadTheFloor()
    {
        var level = new InputLevel(Rate);
        level.Add(new float[Rate]);

        LevelReading reading = level.Snapshot();

        Assert.Equal(LevelReading.FloorDb, reading.RmsDb);
        Assert.Equal(LevelReading.FloorDb, reading.PeakDb);
    }

    [Fact]
    public void TheSpreadOfTheBlocks_IsTheDifferenceBetweenTheQuietAndTheLoudMoments()
    {
        var level = new InputLevel(Rate);
        level.Add(Tone(0.5, Rate / 2));         // half a second at -9 dB RMS
        level.Add(Tone(0.005, Rate / 2));       // half a second 40 dB lower

        LevelReading reading = level.Snapshot();

        Assert.True(reading.P90Db - reading.P10Db > 35, $"p10 {reading.P10Db:F1}, p90 {reading.P90Db:F1}");
        Assert.True(reading.P90Db > -12 && reading.P10Db < -45);
    }

    [Fact]
    public void OnlyTheLastSecondCounts()
    {
        var level = new InputLevel(Rate);
        level.Add(Tone(0.5, 3 * Rate));
        level.Add(new float[Rate]);

        Assert.Equal(LevelReading.FloorDb, level.Snapshot().RmsDb);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(333)]
    public void TheBlockSizeTheAudioArrivesIn_ChangesNothing(int block)
    {
        float[] audio = Tone(0.25, 2 * Rate);
        var whole = new InputLevel(Rate);
        whole.Add(audio);
        var pieces = new InputLevel(Rate);
        for (int at = 0; at < audio.Length; at += block)
        {
            pieces.Add(audio.AsSpan(at, Math.Min(block, audio.Length - at)));
        }

        Assert.Equal(whole.Snapshot(), pieces.Snapshot());
    }
}

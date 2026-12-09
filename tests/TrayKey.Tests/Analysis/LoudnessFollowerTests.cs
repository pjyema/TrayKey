// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// The energy that moves the light: loudness as heard (ITU-R BS.1770's K-weighting over 400 ms, EBU R 128's momentary loudness), measured against the
/// music's own recent loud level and not against full scale, so a track played quietly gives the same light and a drop after a breakdown a
/// stronger one.
/// </summary>
public class LoudnessFollowerTests
{
    private const int Rate = 22050;

    private static float[] Sine(double frequency, double amplitude, double seconds, int rate = Rate) =>
        [.. Enumerable.Range(0, (int)(seconds * rate)).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / rate)))];

    private static float[] Noise(double amplitude, double seconds, int seed = 1)
    {
        var random = new Random(seed);
        return [.. Enumerable.Range(0, (int)(seconds * Rate)).Select(_ => (float)(amplitude * ((random.NextDouble() * 2) - 1)))];
    }

    [Fact]
    public void TheKWeightingAt48kHz_IsTheStandardsOwnCoefficients()
    {
        // ITU-R BS.1770-4, Tables 1 and 2: the shelving filter and the high-pass at 48 kHz.
        (double[] shelfB, double[] shelfA, double[] highPassB, double[] highPassA) = KWeighting.Coefficients(48000);

        Assert.Equal([1.53512485958697, -2.69169618940638, 1.19839281085285], shelfB, new ToleranceComparer(1e-6));
        Assert.Equal([1.0, -1.69065929318241, 0.73248077421585], shelfA, new ToleranceComparer(1e-6));
        Assert.Equal([1.0, -2.0, 1.0], highPassB, new ToleranceComparer(1e-6));
        Assert.Equal([1.0, -1.99004745483398, 0.99007225036621], highPassA, new ToleranceComparer(1e-6));
    }

    [Theory]
    [InlineData(48000)]
    [InlineData(22050)]
    public void AFullScaleSineAt997Hz_ReadsMinus3Lufs_AtAnyRate(int rate)
    {
        // BS.1770: a 997 Hz sine at full scale, in one channel, is -3.01 LUFS: the offset of -0.691 is the K-weighting's gain there.
        var follower = new LoudnessFollower(rate);

        follower.Add(Sine(997, 1.0, 2.0, rate));

        Assert.InRange(follower.MomentaryLufs, -3.1, -2.9);
    }

    [Fact]
    public void TheSameMusicAtMinus20Db_GivesTheSameEnergy_OnceTheReferenceHasFilled()
    {
        var loud = new LoudnessFollower(Rate);
        var quiet = new LoudnessFollower(Rate);
        // loud passages and a quiet one: it has a level of its own
        float[] music = [.. Noise(0.3, 6.0, 1), .. Noise(0.05, 3.0, 2), .. Noise(0.3, 6.0, 3), .. Noise(0.05, 3.0, 4)];

        loud.Add(music);
        quiet.Add([.. music.Select(v => v * 0.1f)]);

        Assert.InRange(quiet.Energy, loud.Energy - 0.02, loud.Energy + 0.02);
        Assert.InRange(quiet.ReferenceLufs, loud.ReferenceLufs - 20.2, loud.ReferenceLufs - 19.8);
    }

    [Fact]
    public void AStepUpOf10LU_RaisesTheEnergy_WithinHalfASecond()
    {
        var follower = new LoudnessFollower(Rate);
        follower.Add(Noise(0.2, 12.0));                       // the reference is this level
        double atTheReference = follower.Energy;
        follower.Add(Noise(0.2 * 0.316, 6.0, 2));             // a breakdown 10 LU down: the energy falls
        double low = follower.Energy;

        follower.Add(Noise(0.2, 0.5, 3));                     // and back up

        Assert.True(atTheReference > 0.8, $"at its own loud level the energy is high: {atTheReference}");
        Assert.True(low < 0.3, $"10 LU under it, the energy is low: {low}");
        Assert.True(follower.Energy > low + 0.4, $"half a second of the loud level lifts it: {low} to {follower.Energy}");
    }

    [Fact]
    public void ADropAfterABreakdown_IsStrongerThanTheMusicBefore_AndThenSettles()
    {
        var follower = new LoudnessFollower(Rate);
        follower.Add(Noise(0.05, 20.0));                      // a quiet intro: the reference is low

        follower.Add(Noise(0.4, 1.0, 2));                     // then the drop, 18 dB up

        Assert.True(follower.Energy > 0.95, $"the drop is at full: {follower.Energy}");
        follower.Add(Noise(0.4, 25.0, 3));                    // held for a long time, it becomes the music's level
        Assert.InRange(follower.Energy, 0.85, 1.0);
        double reference = follower.ReferenceLufs;
        follower.Add(Noise(0.4 * 0.5, 2.0, 4));              // and 6 LU under it, it is half
        Assert.InRange(follower.Energy, 0.35, 0.65);
        Assert.InRange(follower.ReferenceLufs, reference - 0.5, reference + 0.5);
    }

    [Fact]
    public void Silence_IsNotMusic_ItDoesNotMoveTheReference_AndTheEnergyFallsToNothing()
    {
        var follower = new LoudnessFollower(Rate);
        follower.Add(Noise(0.3, 12.0));
        double reference = follower.ReferenceLufs;

        follower.Add(new float[Rate * 25]);                   // far longer than the reference's twenty seconds

        // only the decaying tail of the last 400 ms was added, and no silence is
        Assert.InRange(follower.ReferenceLufs, reference - 0.05, reference + 0.05);
        Assert.True(follower.Energy < 0.01, $"{follower.Energy}");
    }

    [Fact]
    public void BeforeAnythingIsHeard_ThereIsNoLoudnessAndNoEnergy_AndAResetForgetsAll()
    {
        var follower = new LoudnessFollower(Rate);
        Assert.True(double.IsNaN(follower.MomentaryLufs));
        Assert.Equal(0.0, follower.Energy);

        follower.Add(Noise(0.3, 5.0));
        Assert.True(follower.Energy > 0);

        follower.Reset();

        Assert.True(double.IsNaN(follower.MomentaryLufs));
        Assert.Equal(0.0, follower.Energy);
        Assert.True(double.IsNaN(follower.ReferenceLufs));
    }

    [Fact]
    public void WhatIsGivenInPieces_IsWhatIsGivenWhole()
    {
        float[] music = Noise(0.2, 8.0);
        var whole = new LoudnessFollower(Rate);
        var pieces = new LoudnessFollower(Rate);

        whole.Add(music);
        for (int i = 0; i < music.Length; i += 700)
        {
            pieces.Add(music.AsSpan(i, Math.Min(700, music.Length - i)));
        }

        Assert.Equal(whole.MomentaryLufs, pieces.MomentaryLufs, precision: 9);
        Assert.Equal(whole.Energy, pieces.Energy, precision: 9);
        Assert.Equal(whole.ReferenceLufs, pieces.ReferenceLufs, precision: 9);
    }

    private sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double obj) => 0;
    }
}

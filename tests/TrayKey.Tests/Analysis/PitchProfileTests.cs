// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class PitchProfileTests
{
    [Fact]
    public void ItIsScaledSoTheStrongestNoteIsOne()
    {
        double[] energies = [10, 0, 5, 0, 2.5, 0, 0, 20, 0, 0, 0, 1];

        Assert.True(PitchProfile.TryCreate(energies, out PitchProfile? profile));

        Assert.Equal(1f, profile![7]);
        Assert.Equal(0.5f, profile[0]);
        Assert.Equal(0.25f, profile[2]);
        Assert.Equal(0.125f, profile[4]);
        Assert.Equal(0.05f, profile[11], precision: 6);
        Assert.Equal(0f, profile[1]);
        Assert.Equal(7, profile.Strongest);
    }

    [Fact]
    public void ItIsTheSameShapeWhateverTheLoudness()
    {
        double[] quiet = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        double[] loud = [.. quiet.Select(e => e * 1000)];

        Assert.True(PitchProfile.TryCreate(quiet, out PitchProfile? a));
        Assert.True(PitchProfile.TryCreate(loud, out PitchProfile? b));

        Assert.Equal(a!.AsSpan().ToArray(), b!.AsSpan().ToArray());
    }

    [Fact]
    public void ThereIsNoProfileOfSilence()
    {
        Assert.False(PitchProfile.TryCreate(new double[12], out PitchProfile? profile));
        Assert.Null(profile);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(0)]
    public void ItNeedsExactlyTwelveNotes(int length)
    {
        Assert.False(PitchProfile.TryCreate(new double[length].Select(_ => 1.0).ToArray(), out _));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-0.5)]
    public void ANumberThatIsNotAnEnergy_IsRefusedWhole_NotQuietlyZeroed(double bad)
    {
        double[] energies = [1, 1, 1, bad, 1, 1, 1, 1, 1, 1, 1, 1];

        Assert.False(PitchProfile.TryCreate(energies, out _));
    }

    [Fact]
    public void WhatComesBackCannotBeChangedThroughTheInput()
    {
        double[] energies = [4, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2];
        Assert.True(PitchProfile.TryCreate(energies, out PitchProfile? profile));

        energies[0] = 0;

        Assert.Equal(1f, profile![0]);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The moments a chord is put on once the beats are known: the beats and the half beats, and the move of a time onto one.</summary>
public class ChordBeatsTests
{
    [Fact]
    public void TheTatums_AreTheBeats_AndTheMidpointOfEveryTwoNeighbours()
    {
        Assert.Equal([1.0, 1.25, 1.5, 1.875, 2.25], ChordBeats.Tatums([1.0, 1.5, 2.25]));
        Assert.Empty(ChordBeats.Tatums([]));
        Assert.Equal([3.0], ChordBeats.Tatums([3.0]));
    }

    [Fact]
    public void ASnap_MovesToTheNearestTatumWithinTheLimit_AndOtherwiseLeavesTheTimeAlone()
    {
        double[] tatums = [1.0, 1.5, 2.0];

        Assert.Equal(1.5, ChordBeats.Snap(1.42, tatums, within: 0.12));
        Assert.Equal(1.5, ChordBeats.Snap(1.55, tatums, within: 0.12));
        Assert.Equal(1.25, ChordBeats.Snap(1.25, tatums, within: 0.12));
        Assert.Equal(0.5, ChordBeats.Snap(0.5, tatums, within: 0.12));
        Assert.Equal(1.7, ChordBeats.Snap(1.7, [], within: 0.12));
    }

    [Fact]
    public void ATimeBetweenTwoTatums_GoesToTheNearerOne_WhateverTheSideItLiesOn()
    {
        double[] tatums = [1.0, 1.2];

        Assert.Equal(1.0, ChordBeats.Snap(1.09, tatums, within: 0.12));
        Assert.Equal(1.2, ChordBeats.Snap(1.11, tatums, within: 0.12));
        Assert.Equal(1.0, ChordBeats.Snap(1.0, tatums, within: 0.0));
    }
}

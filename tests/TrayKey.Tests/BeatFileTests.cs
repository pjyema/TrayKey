// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>Beat files: one beat a line, its time in seconds first and anything after it (a beat's position in the bar, say) ignored.</summary>
public class BeatFileTests
{
    [Fact]
    public void ABeatsFile_ReadsAsTimes_WhateverFollowsTheTime()
    {
        IReadOnlyList<double> beats = BeatFile.Read(["0.217\t3", "0.695 4", "  1.173   1  extra", "2.5"]);

        Assert.Equal([0.217, 0.695, 1.173, 2.5], beats);
    }

    [Fact]
    public void BlankLinesAndComments_AreSkipped() =>
        Assert.Equal([1.0, 2.0], BeatFile.Read(["# a comment", string.Empty, "1.0", "   ", "2.0"]));

    [Fact]
    public void TheNumbersAreReadTheSameInEveryCulture()
    {
        System.Globalization.CultureInfo before = Thread.CurrentThread.CurrentCulture;
        try
        {
            var commaForTheDecimalPoint = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
            commaForTheDecimalPoint.NumberFormat.NumberDecimalSeparator = ",";
            Thread.CurrentThread.CurrentCulture = commaForTheDecimalPoint;

            Assert.Equal([0.5], BeatFile.Read(["0.5"]));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("beat")]
    [InlineData("-1.0")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void ABadLine_IsRefused_WithItsLineNumber(string line)
    {
        FormatException error = Assert.Throws<FormatException>(() => BeatFile.Read(["1.0", line]));

        Assert.Contains("line 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyFile_IsNoBeats() => Assert.Empty(BeatFile.Read([]));
}

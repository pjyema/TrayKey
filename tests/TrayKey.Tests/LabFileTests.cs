// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>The .lab files chords are written in: one line a chord, start and end in seconds, then the label.</summary>
public class LabFileTests
{
    private static string[] LinesOf(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void ALabFile_ReadsAsIntervals_WhateverSeparatesTheFields()
    {
        string[] lines = ["0.000000 1.500000 N", "1.500\t3.25\tA:min", "  3.25   4   Bb:maj7  "];

        IReadOnlyList<LabeledInterval> intervals = LabFile.Read(lines);

        Assert.Equal([new LabeledInterval(0, 1.5, "N"), new LabeledInterval(1.5, 3.25, "A:min"), new LabeledInterval(3.25, 4, "Bb:maj7")], intervals);
    }

    [Fact]
    public void BlankLinesAndComments_AreSkipped()
    {
        IReadOnlyList<LabeledInterval> intervals = LabFile.Read(["# a comment", string.Empty, "0 1 C", "   "]);

        Assert.Single(intervals);
    }

    [Fact]
    public void AFileWrittenOut_ReadsBackAsItself_AndWritesBackAsTheSameText()
    {
        LabeledInterval[] intervals = [new(0, 0.123456, "N"), new(0.123456, 7.5, "C#:min"), new(7.5, 12.000001, "X")];

        string text = LabFile.Write(intervals);

        Assert.Equal(intervals, LabFile.Read(LinesOf(text)));
        Assert.Equal("0\t0.123456\tN\n0.123456\t7.5\tC#:min\n7.5\t12.000001\tX\n", text);
        Assert.Equal(text, LabFile.Write(LabFile.Read(LinesOf(text))));
    }

    [Fact]
    public void TheNumbersAreReadAndWrittenTheSameInEveryCulture()
    {
        CultureInfo before = Thread.CurrentThread.CurrentCulture;
        try
        {
            var commaForTheDecimalPoint = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            commaForTheDecimalPoint.NumberFormat.NumberDecimalSeparator = ",";       // what de-DE does, without needing the machine to have it
            Thread.CurrentThread.CurrentCulture = commaForTheDecimalPoint;

            Assert.Equal(new LabeledInterval(0.5, 1.25, "C"), Assert.Single(LabFile.Read(["0.5 1.25 C"])));
            Assert.Equal("0.5\t1.25\tC\n", LabFile.Write([new LabeledInterval(0.5, 1.25, "C")]));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("0 1")]
    [InlineData("zero one C")]
    [InlineData("0 1 C extra")]
    [InlineData("2 1 C")]
    [InlineData("-1 1 C")]
    public void ABadLine_IsRefused_WithItsLineNumber(string line)
    {
        FormatException error = Assert.Throws<FormatException>(() => LabFile.Read(["0 1 N", line]));

        Assert.Contains("line 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyFile_IsAnEmptyList() => Assert.Empty(LabFile.Read([]));
}

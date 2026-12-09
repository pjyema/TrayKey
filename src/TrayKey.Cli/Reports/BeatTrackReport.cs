// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>One track of a beat evaluation, as it is reported and as it is written to <c>--out</c>. Names only, never paths: reports get
/// committed.</summary>
internal sealed record BeatTrackReport(
    string Name, double FMeasure, double Cmlc, double Cmlt, double Amlc, double Amlt, double? MedianSignedErrorSeconds, int MostBeatsInASecond)
{
    /// <summary>With a replay: the scores of the beats the pulse expected a period ahead of each one it told of.</summary>
    public double? ExpectedFMeasure { get; init; }

    public double? ExpectedCmlt { get; init; }

    public double? ExpectedAmlt { get; init; }

    /// <summary>With a replay: how many beats the light was told of.</summary>
    public int? ToldBeats { get; init; }

    /// <summary>With a replay: the tempo of the annotation (the median beat interval), and the one the panel showed (the median over the
    /// track).</summary>
    public double? ReferenceBpm { get; init; }

    public double? ShownBpm { get; init; }
}

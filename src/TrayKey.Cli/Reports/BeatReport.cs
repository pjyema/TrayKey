// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Reports;

/// <summary>The machine-readable result of a beat evaluation.</summary>
internal sealed record BeatReport
{
    public required DateTimeOffset GeneratedAt { get; init; }

    /// <summary>What was scored: another tool's beat files, by the folder's name, or the pulse replayed over the manifest (by its name and
    /// settings).</summary>
    public required string Source { get; init; }

    public required IReadOnlyList<BeatTrackReport> Tracks { get; init; }

    public required BeatPool Pooled { get; init; }

    /// <summary>With a replay: the beats the pulse expected a period ahead, pooled.</summary>
    public BeatPool? Expected { get; init; }

    /// <summary>With a replay: the beats told of with a stability of at least <see cref="FadeBelow"/>, pooled: the ones the light would
    /// flash on.</summary>
    public BeatPool? AtFade { get; init; }

    /// <summary>With a replay: how many beats were told of in each bin of stability (0.0-0.1 up to 1.0), and how many were within 70 ms of
    /// an annotated one.</summary>
    public IReadOnlyList<int>? StabilityBeats { get; init; }

    public IReadOnlyList<int>? StabilityRight { get; init; }

    /// <summary>With a replay: the stability under which a beat was more often wrong than right (what the pulse fades under); 0 if no bin
    /// was.</summary>
    public double? FadeBelow { get; init; }

    /// <summary>With a replay: the same for the beats the pulse expected a period ahead, each with the stability it was expected with.</summary>
    public IReadOnlyList<int>? ExpectedStabilityBeats { get; init; }

    public IReadOnlyList<int>? ExpectedStabilityRight { get; init; }

    public double? ExpectedFadeBelow { get; init; }

    /// <summary>With a replay: how many tracks had a tempo shown and an annotated tempo, and for how many the shown one was within 4 %,
    /// and within 4 % allowing octave errors.</summary>
    public int? TempoTracks { get; init; }

    public int? TempoAccurate { get; init; }

    public int? TempoAccurateUpToOctave { get; init; }

    /// <summary>With a replay: the follower's settings, in words.</summary>
    public string? Settings { get; init; }

    /// <summary>With a replay: the machine it ran on (<see cref="MachineDescription"/>).</summary>
    public string? Machine { get; init; }

    /// <summary>With a replay: the pulse's time, seconds of processing for each second of audio, on the one thread that replays a track.</summary>
    public double? ReplaySecondsPerAudioSecond { get; init; }
}

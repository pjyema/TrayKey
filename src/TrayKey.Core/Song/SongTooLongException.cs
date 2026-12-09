// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>A song longer than <see cref="SongAnalyzer.LongestSeconds"/>: its samples would take too much memory to analyse, so it is refused
/// before any work.</summary>
public sealed class SongTooLongException(double seconds)
    : Exception($"The song is {seconds:F0} s long; the longest that is analysed is {SongAnalyzer.LongestSeconds:F0} s.")
{
    /// <summary>The length of the song that was refused.</summary>
    public double Seconds { get; } = seconds;
}

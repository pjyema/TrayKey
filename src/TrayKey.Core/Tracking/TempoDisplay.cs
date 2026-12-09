// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Tracking;

/// <summary>How a detected tempo becomes the one on screen: folded into the person's BPM range.</summary>
/// <remarks>
/// It changes what is shown, not what is detected. The <see cref="Range"/> is a standing preference (DJs mix in 70-140 and want every track
/// read inside it), applied to what is playing and to every track of the recent list alike.
/// </remarks>
public sealed class TempoDisplay
{
    /// <summary>The range every tempo is folded into.</summary>
    public BpmRange Range { get; set; } = BpmRange.Auto;

    /// <summary>The tempo as it is shown. <c>null</c> stays <c>null</c>.</summary>
    public TempoEstimate? Shown(TempoEstimate? tempo) => tempo is null ? null : tempo with { Bpm = BpmRanges.Fold(tempo.Bpm, Range) };

    /// <summary>A track of the recent list with its tempo as it is shown.</summary>
    public TrackEntry ShownTrack(TrackEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry with { Tempo = Shown(entry.Tempo) };
    }
}

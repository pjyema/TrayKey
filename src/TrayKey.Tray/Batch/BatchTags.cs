// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio.Tags;
using TrayKey.Core.Song;

namespace TrayKey.Tray.Batch;

/// <summary>What would be written into a file's tags.</summary>
internal static class BatchTags
{
    /// <summary>The key in the person's notation and the BPM as a whole number, rounded as the windows round it. A value the app shows with a
    /// question mark, because too little was heard for it to mean much, is left out: a tag has no room for the doubt.</summary>
    public static TagValues Wanted(SongKeyAndTempo? found, KeyNotationStyle notation, Accidentals accidentals) => new(
        found?.Key is { IsSettled: true } key ? KeyNames.Code(key.Key, notation, ascii: true, accidentals) : null,
        found?.Tempo is { IsSettled: true } tempo ? tempo.Bpm.ToString("F0", CultureInfo.InvariantCulture) : null);

    /// <summary>What <i>Write tags</i> would change in <paramref name="file"/>: nothing for a file that was not analysed, takes no tags or
    /// has tags that cannot be read.</summary>
    public static TagValues Changes(BatchFile file, KeyNotationStyle notation, Accidentals accidentals, bool replaceExisting) =>
        file is { Writable: true, State: BatchState.Analysed, Tags: { } current, Result.Found: { } found }
            ? TagWriter.Changes(current, Wanted(found, notation, accidentals), replaceExisting)
            : TagValues.None;
}

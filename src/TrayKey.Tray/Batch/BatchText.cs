// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio.Tags;
using TrayKey.Core.Song;
using TrayKey.Tray.Analysis;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Batch;

/// <summary>The words in the folder window's rows.</summary>
internal static class BatchText
{
    /// <summary>A key or BPM a file is not tagged with.</summary>
    private const string None = "—";

    public static string Key(BatchFile file, KeyNotationStyle notation, Accidentals accidentals) =>
        file.Result?.Found?.Key is { } key
            ? DisplayText.NameWithCode(key.Key, notation, accidentals: accidentals) + (key.IsSettled ? string.Empty : "?")
            : string.Empty;

    public static string Bpm(BatchFile file) =>
        file.Result?.Found?.Tempo is { } tempo
            ? tempo.Bpm.ToString("F0", CultureInfo.InvariantCulture) + (tempo.IsSettled ? string.Empty : "?")
            : string.Empty;

    /// <summary>A tag as the file has it; blank while it has not been read, and when it cannot be.</summary>
    public static string Tagged(TagValues? tags, Func<TagValues, string?> value) =>
        tags is null ? string.Empty : value(tags) ?? None;

    public static string Status(BatchFile file, KeyNotationStyle notation, Accidentals accidentals, bool replaceExisting)
    {
        if (file.Outcome is { } outcome)
        {
            return Outcome(outcome);
        }

        return file.State switch
        {
            BatchState.Waiting => Strings.Batch_StatusWaiting,
            BatchState.Analysing => Strings.Batch_StatusAnalysing,
            BatchState.Stopped => Strings.Batch_StatusStopped,
            _ when file.Result?.Problem is { } problem => Problem(problem),
            _ when !file.Writable => Strings.Batch_StatusNotWritable,
            _ when file.Tags is null => Strings.Batch_StatusTagsUnread,
            _ when BatchTags.Changes(file, notation, accidentals, replaceExisting) != TagValues.None => Strings.Batch_StatusReady,
            _ when BatchTags.Wanted(file.Result?.Found, notation, accidentals) == TagValues.None => Strings.Batch_StatusNothing,
            _ => Strings.Batch_StatusTagged,
        };
    }

    private static string Problem(AnalysisProblem problem) => problem switch
    {
        AnalysisProblem.Unreadable => Strings.Batch_StatusUnreadable,
        AnalysisProblem.TooLong => Words.Format(Strings.Batch_StatusTooLong, (int)(SongAnalyzer.LongestSeconds / 60)),
        AnalysisProblem.Silent => Strings.Batch_StatusSilent,
        AnalysisProblem.Stopped => Strings.Batch_StatusStopped,
        _ => Strings.Batch_StatusFailed,
    };

    private static string Outcome(TagWriteOutcome outcome) => outcome switch
    {
        TagWriteOutcome.Written => Strings.Batch_StatusWritten,
        TagWriteOutcome.Unchanged => Strings.Batch_StatusTagged,
        TagWriteOutcome.NotWritable => Strings.Batch_StatusNotWritable,
        TagWriteOutcome.ReadOnly => Strings.Batch_StatusReadOnly,
        TagWriteOutcome.InUse => Strings.Batch_StatusInUse,
        TagWriteOutcome.DiskFull => Strings.Batch_StatusDiskFull,
        TagWriteOutcome.Unsupported => Strings.Batch_StatusUnsupported,
        TagWriteOutcome.NotSafe => Strings.Batch_StatusNotSafe,
        _ => Strings.Batch_StatusWriteFailed,
    };
}

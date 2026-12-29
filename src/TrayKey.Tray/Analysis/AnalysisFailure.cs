// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Core.Song;

namespace TrayKey.Tray.Analysis;

/// <summary>What an error from decoding or analysing a file means to a person, one rule for the song window and the folder window.</summary>
internal static class AnalysisFailure
{
    public static AnalysisProblem Of(Exception exception) => exception switch
    {
        SongTooLongException => AnalysisProblem.TooLong,
        IOException or UnauthorizedAccessException or NotSupportedException or COMException or InvalidDataException or ArgumentException
            => AnalysisProblem.Unreadable,
        _ => AnalysisProblem.Failed,
    };

    /// <summary>What the log says of an error: its kind and code, never its message, which .NET's file errors fill with the song's path.
    /// </summary>
    public static string Describe(Exception exception) => $"{exception.GetType().Name} (0x{exception.HResult:X8})";
}

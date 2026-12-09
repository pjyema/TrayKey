// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Shell;

namespace TrayKey.Tray.Analysis;

/// <summary>What a drag of files over a window means for the analysis: one file the app decodes is a song to open; anything else (several files,
/// text, a kind it cannot read) is not, so the pointer says no before the person lets go. The analysis window and the panel share it.</summary>
internal static class SongDrop
{
    /// <summary>Copy for one song, nothing for anything else.</summary>
    internal static DragDropEffects EffectFor(System.Windows.Forms.IDataObject? data) =>
        OneSong(data) is null ? DragDropEffects.None : DragDropEffects.Copy;

    /// <summary>The path of the one supported file in <paramref name="data"/>, or null.</summary>
    internal static string? OneSong(System.Windows.Forms.IDataObject? data)
    {
        if (data is ITypedDataObject typed
            && typed.TryGetData(DataFormats.FileDrop, out string[]? files)
            && files is { Length: 1 } && FileOpenRequest.IsAcceptable(files[0]))
        {
            return files[0];
        }

        return null;
    }
}

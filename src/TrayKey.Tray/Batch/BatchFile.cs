// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio.Tags;

namespace TrayKey.Tray.Batch;

/// <summary>One row of the folder window. Changed on the UI thread only.</summary>
/// <param name="path">The file.</param>
/// <param name="name">How the row names it: its path inside the folder.</param>
internal sealed class BatchFile(string path, string name)
{
    public string Path { get; } = path;

    public string Name { get; } = name;

    /// <summary>Whether this kind of file takes tags.</summary>
    public bool Writable { get; } = AudioFileTags.FormatOf(path) is not null;

    public BatchState State { get; set; } = BatchState.Waiting;

    public BatchResult? Result { get; set; }

    /// <summary>The key and BPM the file is tagged with now.</summary>
    public TagValues? Tags { get; set; }

    /// <summary>What the last <i>Write tags</i> did to the file, or <c>null</c> before it.</summary>
    public TagWriteOutcome? Outcome { get; set; }
}

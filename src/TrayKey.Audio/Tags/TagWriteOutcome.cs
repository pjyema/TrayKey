// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio.Tags;

/// <summary>What became of one file that was asked to take tags. In every case but <see cref="Written"/> the file is as it was.</summary>
public enum TagWriteOutcome
{
    Written,

    /// <summary>The file already has what would be written, or has tags that were not to be replaced.</summary>
    Unchanged,

    /// <summary>A kind of file whose tags are not written.</summary>
    NotWritable,

    /// <summary>The file, or its folder, may not be written to.</summary>
    ReadOnly,

    /// <summary>Another program has the file open.</summary>
    InUse,

    DiskFull,

    /// <summary>The file is damaged, is not what its name says, or has a layout that cannot be checked.</summary>
    Unsupported,

    /// <summary>The rewritten copy did not keep everything else exactly, so it was thrown away.</summary>
    NotSafe,

    Failed,
}

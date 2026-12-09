// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>How a key is written for a person to read.</summary>
public enum KeyNotationStyle
{
    /// <summary>"A minor", "D♭ major".</summary>
    Musical,

    /// <summary>The Camelot wheel: "8A", "3B". What most DJ software shows.</summary>
    Camelot,

    /// <summary>Open Key: "1m", "8d". Traktor's wheel.</summary>
    OpenKey,
}

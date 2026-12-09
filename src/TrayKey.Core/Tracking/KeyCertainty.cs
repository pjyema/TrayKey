// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Tracking;

/// <summary>How much a displayed key can be trusted, in the few grades the UI has words for.</summary>
public enum KeyCertainty
{
    /// <summary>Too little audio has been heard for the key to mean much.</summary>
    Settling,

    /// <summary>The key is right about four times in five.</summary>
    Confident,

    /// <summary>The key is right about two times in three.</summary>
    FairlySure,

    /// <summary>The key is right about half the time, but it, or its relative, is right about three times in four.</summary>
    ProbablyRelative,

    /// <summary>The key is right about half the time or less.</summary>
    Unsure,
}

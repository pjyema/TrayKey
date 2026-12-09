// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>What looking for a newer version came to.</summary>
public enum UpdateOutcome
{
    /// <summary>No answer: offline, a timeout, a refusal, or a reply that makes no sense. Never an exception.</summary>
    CouldNotCheck,

    /// <summary>The latest published release is this version or an older one.</summary>
    UpToDate,

    /// <summary>A newer release is published.</summary>
    NewerAvailable,
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Logging;

/// <summary>A log that keeps nothing, for hosts and tests that have no use for one.</summary>
public sealed class NullDiagnosticLog : IDiagnosticLog
{
    public static NullDiagnosticLog Instance { get; } = new();

    public void Record(string category, string message)
    {
    }

    public IReadOnlyList<DiagnosticEvent> Recent(int count) => [];
}

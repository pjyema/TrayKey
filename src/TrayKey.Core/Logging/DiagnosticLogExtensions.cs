// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Logging;

/// <summary>Recording an exception the same way everywhere.</summary>
public static class DiagnosticLogExtensions
{
    /// <summary>Records a detail that only a detailed log keeps (a beta build's: <see cref="IDiagnosticLog.Verbose"/>), such as each choice a
    /// person made or each change of the key shown; in every other log it does nothing.</summary>
    public static void Detail(this IDiagnosticLog log, string category, string message)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (log.Verbose)
        {
            log.Record(category, message);
        }
    }

    /// <summary>Records <paramref name="what"/> and the exception's type and message, for the log and never the screen.</summary>
    public static void Record(this IDiagnosticLog log, string category, string what, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(log);
        log.Record(category, exception is null ? $"{what}: no error given" : $"{what}: {exception.GetType().Name}: {exception.Message}");
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text;

namespace TrayKey.Core.Logging;

/// <summary>The text "Copy diagnostics" puts on the clipboard: what the app is running on and what it was doing,
/// for pasting into a bug report.</summary>
public static class DiagnosticsReport
{
    /// <summary>How many recent events the report carries.</summary>
    public const int EventCount = 50;

    public static string Format(IReadOnlyList<(string Name, string Value)> facts, IReadOnlyList<DiagnosticEvent> events)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(events);

        var text = new StringBuilder();
        text.AppendLine("TrayKey diagnostics");
        text.AppendLine("Nothing here names a song or an artist: only what the app did. Paths under your user folder are shortened.");
        text.AppendLine();

        foreach ((string name, string value) in facts)
        {
            text.AppendLine($"{name}: {value}");
        }

        text.AppendLine();
        if (events.Count == 0)
        {
            text.AppendLine("No events yet.");
            return text.ToString();
        }

        IEnumerable<DiagnosticEvent> shown = events.Skip(Math.Max(0, events.Count - EventCount));
        text.AppendLine($"Last {Math.Min(events.Count, EventCount)} events, oldest first:");
        foreach (DiagnosticEvent entry in shown)
        {
            text.AppendLine(RollingFileLog.Format(entry));
        }

        return text.ToString();
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;

namespace TrayKey.Cli.Reports;

/// <summary>Reads and writes <see cref="EvalReport"/> as indented JSON, nulls omitted.</summary>
internal static class EvalReportFile
{
    public static void Write(EvalReport report, string path) => ReportFile.Write(report, path);

    /// <summary>Returns <c>null</c> (having already printed why) if <paramref name="path"/> cannot be read.</summary>
    public static EvalReport? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<EvalReport>(File.ReadAllText(path), ReportFile.Options);
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            Console.Error.WriteLine($"Cannot read baseline '{path}': {exception.Message}");
            return null;
        }
    }
}

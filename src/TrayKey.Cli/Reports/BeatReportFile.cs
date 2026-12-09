// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;

namespace TrayKey.Cli.Reports;

internal static class BeatReportFile
{
    /// <summary>Returns <c>null</c> (having already printed why) if <paramref name="path"/> cannot be read.</summary>
    public static BeatReport? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<BeatReport>(File.ReadAllText(path), ReportFile.Options);
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            Console.Error.WriteLine($"Cannot read baseline '{path}': {exception.Message}");
            return null;
        }
    }
}

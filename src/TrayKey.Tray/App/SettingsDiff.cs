// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Reflection;
using TrayKey.Audio;

namespace TrayKey.Tray.App;

/// <summary>What changed between two sets of settings, one line for each setting, for a beta build's log. Settings are listed by reflection, so a
/// new one is logged without anyone remembering to.</summary>
internal static class SettingsDiff
{
    /// <summary>"Notation: Musical -> Camelot" for each setting that differs, in the order they are declared. Nothing when none does.</summary>
    public static IReadOnlyList<string> Describe(TraySettings before, TraySettings after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        List<string> lines = [];
        foreach (PropertyInfo property in typeof(TraySettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            object? was = property.GetValue(before);
            object? now = property.GetValue(after);
            if (!Equals(was, now))
            {
                lines.Add($"{property.Name}: {Show(was)} -> {Show(now)}");
            }
        }

        return lines;
    }

    private static string Show(object? value) => value switch
    {
        null => "none",
        AudioDevice device => device.Name,
        IFormattable formattable => formattable.ToString(format: null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Evaluation;

/// <summary>
/// Beat annotations as they are exchanged (the Beat This! annotations, <c>mir_eval</c>, madmom): one beat a line, its time in seconds first, and
/// anything after it (a beat's position in the bar, a downbeat mark) left alone. Blank lines and lines starting with <c>#</c> are skipped.
/// Numbers are
/// read in the invariant culture, so a file means the same on every machine.
/// </summary>
public static class BeatFile
{
    /// <summary>Reads the beat times of a file, in the order written.</summary>
    /// <exception cref="FormatException">A line does not start with a time in seconds.</exception>
    public static IReadOnlyList<double> Read(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var beats = new List<double>();
        int number = 0;
        foreach (string line in lines)
        {
            number++;
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            string first = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0];
            if (!double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out double time) || !double.IsFinite(time) || time < 0)
            {
                throw new FormatException($"line {number}: expected a beat time in seconds, not negative: \"{trimmed}\"");
            }

            beats.Add(time);
        }

        return beats;
    }
}

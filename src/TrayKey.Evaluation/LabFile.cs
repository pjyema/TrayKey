// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Text;

namespace TrayKey.Evaluation;

/// <summary>
/// The <c>.lab</c> format chord annotations are exchanged in (Isophonics, <c>mir_eval</c>, madmom): one line for each stretch, start and end
/// in seconds and then the label, separated by blanks. Blank lines and lines starting with <c>#</c> are skipped. Numbers are read and
/// written in the invariant culture, so a file means the same on every machine.
/// </summary>
public static class LabFile
{
    /// <summary>Reads the lines of a file. A line that is not three fields, or whose times are not a stretch, is refused with its line
    /// number.</summary>
    /// <exception cref="FormatException">A line is not a start, an end and a label.</exception>
    public static IReadOnlyList<LabeledInterval> Read(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var intervals = new List<LabeledInterval>();
        int number = 0;
        foreach (string line in lines)
        {
            number++;
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            string[] fields = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 3
                || !double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double start)
                || !double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double end)
                || !double.IsFinite(start) || !double.IsFinite(end)
                || start < 0 || end < start)
            {
                throw new FormatException(
                    $"line {number}: expected a start and an end in seconds, the end no earlier than the start, then a label: \"{trimmed}\"");
            }

            intervals.Add(new LabeledInterval(start, end, fields[2]));
        }

        return intervals;
    }

    /// <summary>The text of a file, a tab between the fields and a line feed after each line, so that what is read back is written back
    /// unchanged.</summary>
    public static string Write(IEnumerable<LabeledInterval> intervals)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        var text = new StringBuilder();
        foreach (LabeledInterval interval in intervals)
        {
            text.Append(interval.Start.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(interval.End.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(interval.Label).Append('\n');
        }

        return text.ToString();
    }
}

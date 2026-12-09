// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Evaluation;

/// <summary>
/// The key a recording is in at each moment, as a reference: a movement that modulates has several, and one label for the whole of it would
/// score a display that follows the music as wrong. Scores the keys a replay showed against the key of the moment instead of against one key.
/// </summary>
public sealed class LocalKeyTimeline
{
    private LocalKeyTimeline(IReadOnlyList<LocalKeySegment> segments)
    {
        Segments = segments;
    }

    public IReadOnlyList<LocalKeySegment> Segments { get; }

    /// <summary>
    /// Reads "start;end;key" lines (seconds, then a key such as "F:maj" or "Eb:min"; the separator may also be a tab or a comma), the form of the
    /// Beethoven and Winterreise datasets' local-key files. A first line that is not numbers is a header. False if no segment could be read, or a
    /// line is neither a header nor a segment.
    /// </summary>
    public static bool TryParse(IEnumerable<string> lines, out LocalKeyTimeline timeline)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var segments = new List<LocalKeySegment>();
        bool first = true;
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (TryReadSegment(line, out LocalKeySegment segment))
            {
                segments.Add(segment);
            }
            else if (!first)
            {
                timeline = new LocalKeyTimeline([]);
                return false;
            }

            first = false;
        }

        timeline = new LocalKeyTimeline(segments);
        return segments.Count > 0;
    }

    private static bool TryReadSegment(string line, out LocalKeySegment segment)
    {
        segment = default;
        // The Winterreise files quote the key ("C:min").
        string[] fields = [.. line.Split([';', '\t', ','], StringSplitOptions.TrimEntries).Select(field => field.Trim('"'))];
        // The datasets write "F:maj"; KeyNotation reads a separator of space, underscore or hyphen.
        if (fields.Length < 3
            || !double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double start)
            || !double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double end)
            || end < start
            || !KeyNotation.TryParse(fields[2].Replace(':', ' '), out MusicalKey key))
        {
            return false;
        }

        segment = new LocalKeySegment(start, end, key);
        return true;
    }

    /// <summary>
    /// The share of the settled display time during which the key on display matched the key of that moment, <paramref name="matches"/> deciding
    /// what matches (the same key, or a compatible one). Settled time with no segment under it (the audio outruns the reference) counts as a miss.
    /// </summary>
    public double ShareOfSettledTime(IReadOnlyList<SettledKeySpan> spans, Func<MusicalKey, MusicalKey, bool> matches)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(matches);

        double settled = spans.Sum(span => span.Seconds);
        if (settled <= 0)
        {
            return 0;
        }

        double matched = 0;
        foreach (SettledKeySpan span in spans)
        {
            double spanEnd = span.AtSeconds + span.Seconds;
            foreach (LocalKeySegment segment in Segments)
            {
                double overlap = Math.Min(spanEnd, segment.EndSeconds) - Math.Max(span.AtSeconds, segment.StartSeconds);
                if (overlap > 0 && matches(span.Estimate.Key, segment.Key))
                {
                    matched += overlap;
                }
            }
        }

        return matched / settled;
    }
}

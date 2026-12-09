// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Evaluation;

/// <summary>Reads a track's known key and tempo out of its file name, for evaluation against a labelled
/// music folder.</summary>
/// <remarks>
/// For the key, recognises the conventions people and DJ tools already use, in this order of trust:
/// <list type="number">
/// <item>A bracketed key anywhere: <c>"Title [G# major].mp3"</c>, <c>"Title (Abm).flac"</c>.</item>
/// <item>A Camelot prefix, as Mixed In Key renames files: <c>"8A - Artist - Title.mp3"</c>.</item>
/// <item>The last <c>" - "</c>-separated part: <c>"Artist - Title - Am.mp3"</c>.</item>
/// </list>
/// A name matching none of these is unlabelled rather than guessed at - a wrong label silently
/// corrupts an evaluation, a missing one only shrinks it.
/// </remarks>
public static partial class TrackLabel
{
    /// <summary>Reads a tempo written as "128 BPM" anywhere in the name, or as the number after a Camelot
    /// prefix - Mixed In Key's "8A - 128 - Title" renaming scheme.</summary>
    public static bool TryParseBpm(string fileName, out double bpm)
    {
        bpm = 0;
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        string name = Path.GetFileNameWithoutExtension(fileName.Trim());
        Match match = BpmPattern().Match(name);
        if (!match.Success)
        {
            match = CamelotThenBpmPattern().Match(name);
        }

        return match.Success
            && double.TryParse(
                match.Groups["bpm"].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out bpm)
            && bpm is >= 40 and <= 250;
    }

    public static bool TryParseFileName(string fileName, out MusicalKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        string name = Path.GetFileNameWithoutExtension(fileName.Trim());

        // Last bracketed group that is a key, so "Title (Remix) [Am]" finds "Am".
        foreach (Match bracketed in BracketedPattern().Matches(name).Reverse())
        {
            if (KeyNotation.TryParse(bracketed.Groups["inner"].Value, out key))
            {
                return true;
            }
        }

        Match camelot = CamelotPrefixPattern().Match(name);
        if (camelot.Success && KeyNotation.TryParse(camelot.Groups["key"].Value, out key))
        {
            return true;
        }

        int lastSeparator = name.LastIndexOf(" - ", StringComparison.Ordinal);
        return lastSeparator >= 0 && KeyNotation.TryParse(name[(lastSeparator + 3)..], out key);
    }

    [GeneratedRegex(@"[\[\(\{](?<inner>[^\[\]\(\)\{\}]+)[\]\)\}]")]
    private static partial Regex BracketedPattern();

    [GeneratedRegex(@"^\s*(?<key>\d{1,2}[ABab])(?:\s*[-_ ]|$)")]
    private static partial Regex CamelotPrefixPattern();

    [GeneratedRegex(@"(?<![\d.])(?<bpm>\d{2,3}(?:\.\d+)?)\s*bpm\b", RegexOptions.IgnoreCase)]
    private static partial Regex BpmPattern();

    [GeneratedRegex(@"^\s*\d{1,2}[ABab]\s*-\s*(?<bpm>\d{2,3}(?:\.\d+)?)\s*-")]
    private static partial Regex CamelotThenBpmPattern();
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Core.Music;

/// <summary>Parses key names the way people and tools write them: "A minor", "Am", "Bbm", "G# major", "Ab", "D♭", "8A" (Camelot), "1m" (Open Key);
/// <see cref="KeyNames"/>
/// writes them. Used to read ground-truth labels (file names, manifests, DJ-software exports), so it is forgiving about spelling but
/// strict about ambiguity: a string it cannot read unambiguously is rejected rather than guessed at.</summary>
public static partial class KeyNotation
{
    private static readonly Dictionary<string, int> PitchClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C"] = 0,
        ["B#"] = 0,
        ["C#"] = 1,
        ["Db"] = 1,
        ["D"] = 2,
        ["D#"] = 3,
        ["Eb"] = 3,
        ["E"] = 4,
        ["Fb"] = 4,
        ["F"] = 5,
        ["E#"] = 5,
        ["F#"] = 6,
        ["Gb"] = 6,
        ["G"] = 7,
        ["G#"] = 8,
        ["Ab"] = 8,
        ["A"] = 9,
        ["A#"] = 10,
        ["Bb"] = 10,
        ["B"] = 11,
        ["Cb"] = 11,
    };

    /// <summary>Parses a tonic spelling such as "Bb", "c#" or "F♯" into a pitch class (C = 0).</summary>
    public static bool TryParsePitchClass(string? text, out int pitchClass)
    {
        pitchClass = -1;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string normalised = text.Trim().Replace('♯', '#').Replace('♭', 'b');
        return PitchClasses.TryGetValue(normalised, out pitchClass);
    }

    /// <summary>Parses a key in standard or Camelot notation.</summary>
    public static bool TryParse(string? text, out MusicalKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        Match camelot = CamelotPattern().Match(text);
        if (camelot.Success)
        {
            int number = int.Parse(camelot.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (number is < 1 or > 12)
            {
                return false;
            }

            bool minor = camelot.Groups["letter"].Value is "A" or "a";
            key = MusicalKey.FromCamelot(number, minor ? KeyMode.Minor : KeyMode.Major);
            return true;
        }

        Match openKey = OpenKeyPattern().Match(text);
        if (openKey.Success)
        {
            int number = int.Parse(openKey.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (number is < 1 or > 12)
            {
                return false;
            }

            bool minor = openKey.Groups["letter"].Value is "m" or "M";
            key = MusicalKey.FromOpenKey(number, minor ? KeyMode.Minor : KeyMode.Major);
            return true;
        }

        Match name = NamePattern().Match(text);
        if (!name.Success || !TryParsePitchClass(name.Groups["tonic"].Value, out int pitchClass))
        {
            return false;
        }

        string mode = name.Groups["mode"].Value;
        KeyMode? parsedMode = mode switch
        {
            "" or "M" => KeyMode.Major,
            "m" => KeyMode.Minor,
            _ when mode.StartsWith("maj", StringComparison.OrdinalIgnoreCase) => KeyMode.Major,
            _ when mode.StartsWith("min", StringComparison.OrdinalIgnoreCase) => KeyMode.Minor,
            _ => null,
        };

        if (parsedMode is null)
        {
            return false;
        }

        key = new MusicalKey(pitchClass, parsedMode.Value);
        return true;
    }

    /// <summary>Parses a key, throwing <see cref="FormatException"/> if it cannot.</summary>
    public static MusicalKey Parse(string text) =>
        TryParse(text, out MusicalKey key)
            ? key
            : throw new FormatException($"Cannot read '{text}' as a musical key.");

    // "8A", "08b", "12B". The letter is the whole distinction between major and minor, so it is
    // required - a bare "8" is ambiguous.
    [GeneratedRegex(@"^\s*(?<number>\d{1,2})\s*(?<letter>[ABab])\s*$")]
    private static partial Regex CamelotPattern();

    // "1d", "08m", "12D". d is major (dur), m is minor (moll). Digits first, so it cannot be a key name.
    [GeneratedRegex(@"^\s*(?<number>\d{1,2})\s*(?<letter>[dDmM])\s*$")]
    private static partial Regex OpenKeyPattern();

    // "A", "Am", "A minor", "Bb major", "c#-min", "F♯m". A lone lowercase "m" means minor and a
    // lone capital "M" means major, which is how chord-symbol notation uses them.
    [GeneratedRegex(@"^\s*(?<tonic>[A-Ga-g](?:#|♯|b|♭)?)[\s_-]*(?<mode>(?i:major|maj|minor|min)|m|M)?\s*$")]
    private static partial Regex NamePattern();
}

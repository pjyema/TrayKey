// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The test for words that never moved to the resources: with the pseudo-locale applied, any run of three plain letters left in a text a
/// person can meet is one (<see cref="NoPlainEnglishTests"/>, <see cref="ApplyTextTests"/>).
/// </summary>
internal static partial class PlainEnglish
{
    // What the pseudo-locale leaves alone because it is not the app's own text: the app's name, the unit, and the key names, which are
    // Core's (English in this language, "A♭ major", spoken "A flat major"), and each language's name for itself ("English", "Español": the
    // language box shows them in no other language). The tracks, players and devices the fixtures name are removed first, by their full text.
    private static readonly string[] Allowed = ["TrayKey", "BPM", "major", "minor", "flat", "sharp"];

    [GeneratedRegex("[A-Za-z]{3,}")]
    private static partial Regex ThreeLetters();

    /// <summary>The names the sample states carry: tracks, artists, players and the device, which are other people's words.</summary>
    internal static string[] Fixtures()
    {
        List<string> names = [];
        foreach ((_, PanelState state) in SnapshotRunner.States())
        {
            IEnumerable<TrackEntry> entries = state.Recent.Concat(state.NowPlaying is { } playing ? [playing] : []);
            foreach (TrackEntry entry in entries)
            {
                names.AddRange([entry.Track.Title, entry.Track.Artist, PlayerNames.Of(entry.Track.SourceApp) ?? string.Empty]);
            }

            names.Add(state.Capture.DeviceName ?? string.Empty);
        }

        return [.. names.Where(name => name.Length > 0).Distinct().OrderByDescending(name => name.Length)];
    }

    /// <summary>Fails if any of the texts, found by the walk of a window or a menu, has a run of three plain letters left.</summary>
    public static void NoneLeft(IEnumerable<(string Where, string Text)> texts, string context)
    {
        string[] fixtures = Fixtures();
        List<string> found = [];
        foreach ((string where, string text) in texts)
        {
            string rest = text;
            foreach (string name in fixtures.Concat(Allowed).Concat(UiLanguage.Supported.Select(language => language.Name)))
            {
                rest = rest.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
            }

            string[] words = [.. ThreeLetters().Matches(rest).Select(match => match.Value)];
            if (words.Length > 0)
            {
                found.Add($"{where}: '{text}' has plain {string.Join(", ", words)}");
            }
        }

        Assert.True(found.Count == 0,
            $"{context}: {found.Count} text(s) with plain English left in the " +
            $"pseudo-locale:{Environment.NewLine}{string.Join(Environment.NewLine, found.Distinct())}");
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Flyout;

/// <summary>What the notes view draws: the notes heard, laid against the scale of the key the app has settled on. The point is that a person can
/// check the key against the notes themselves, so the bars show what was <i>heard</i> and the key only decides which are highlighted: a
/// loud note outside the scale (the raised seventh of a minor key, say) is shown as loud and unhighlighted, which is the information.</summary>
internal static class NotesModel
{
    public static IReadOnlyList<NoteBar> Bars(PitchProfile? profile, MusicalKey? key, Accidentals accidentals = Accidentals.Automatic)
    {
        IReadOnlyList<string> names = KeyNames.NoteNames(key, accidentals: accidentals);
        var bars = new NoteBar[PitchProfile.Count];
        for (int pitchClass = 0; pitchClass < bars.Length; pitchClass++)
        {
            bars[pitchClass] = new NoteBar(
                names[pitchClass],
                profile?[pitchClass] ?? 0f,
                InScale: key?.IsInScale(pitchClass) ?? true,
                IsTonic: key is { } known && known.PitchClass == pitchClass);
        }

        return bars;
    }

    /// <summary>The view in words, for a screen reader: the loudest notes, at most four, and only those at least half as loud
    /// as the loudest. "Notes heard: A, E and C are strongest." A view with nothing in it says so.</summary>
    public static string Describe(PitchProfile? profile, MusicalKey? key, Accidentals accidentals = Accidentals.Automatic)
    {
        if (profile is null)
        {
            return Strings.Notes_NoneYet;
        }

        IReadOnlyList<NoteBar> bars = Bars(profile, key, accidentals);
        string[] strongest = [.. bars.Where(bar => bar.Strength >= 0.5f).OrderByDescending(bar => bar.Strength).Take(4).Select(bar => bar.Label)];
        // The strongest note is 1 by construction, so there is always at least one to name.
        string list = strongest.Length == 1
            ? Words.Format(Strings.Notes_OneStrongest, strongest[0])
            : Words.Format(Strings.Notes_ManyStrongest, string.Join(", ", strongest[..^1]), strongest[^1]);

        return Words.Format(Strings.Notes_Heard, list);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.CompilerServices;
using TrayKey.Core.Chords;

namespace TrayKey.Tray.Styling;

/// <summary>The colours of a chord block in the analysis window. A chord has the colour of the key with its root and quality, as the key
/// tiles do, so a song's chords read against its keys. Half of those fills are under 3:1 against a window's background, so the fill never
/// marks the block's edge alone: every block has a 1-pixel outline in the text colour at the least opacity that reaches 3:1.</summary>
internal static class ChordColours
{
    private static readonly ConditionalWeakTable<ThemePalette, StrongBox<Color>> Outlines = new();

    /// <summary>The block's fill: the Camelot colour of the matching key; the muted text colour for no chord; the system's text colour in
    /// high contrast, where the wheel's colours are not used.</summary>
    public static Color FillOf(Chord? chord, ThemePalette palette)
    {
        if (chord is not { } known || palette.HighContrast)
        {
            return chord is null ? palette.MutedText : palette.Text;
        }

        return CamelotBadge.ColourOf(new MusicalKey(known.Root, known.Mode));
    }

    /// <summary>The colour of the chord's name on <paramref name="fill"/>, as on the key tiles.</summary>
    public static Color NameOn(Color fill) => CamelotBadge.TextColourOn(fill);

    /// <summary>The outline: the text colour at the least alpha that has 3:1 against the surface, worked out once per palette. Opaque in high
    /// contrast.</summary>
    public static Color OutlineOn(ThemePalette palette) => palette.HighContrast ? palette.Text : Outlines.GetValue(palette, Work).Value;

    /// <summary>The selected block's border: the text colour, whatever the block's fill, whether the block sounds, is unsure or has the
    /// focus.</summary>
    public static Color SelectionOn(ThemePalette palette) => palette.Text;

    /// <summary>The hair just inside the selection's border: the surface colour, which keeps the border apart from a fill of its own tone.</summary>
    public static Color KeylineOn(ThemePalette palette) => palette.Surface;

    private static StrongBox<Color> Work(ThemePalette palette)
    {
        for (int alpha = 40; alpha < 255; alpha += 5)
        {
            Color candidate = ColourMath.WithAlpha(palette.Text, alpha);
            if (ColourMath.Contrast(ColourMath.Over(candidate, palette.Surface), palette.Surface) >= 3.0)
            {
                return new StrongBox<Color>(candidate);
            }
        }

        return new StrongBox<Color>(palette.Text);
    }
}

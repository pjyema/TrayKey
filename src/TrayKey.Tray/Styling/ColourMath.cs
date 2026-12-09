// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>The little colour arithmetic the panel needs: WCAG contrast, and nudging a colour until it can be seen.</summary>
internal static class ColourMath
{
    /// <summary>WCAG 2.x relative luminance, 0 (black) to 1 (white).</summary>
    public static double Luminance(Color colour)
    {
        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));
    }

    /// <summary>The WCAG contrast ratio of two colours, 1 (identical) to 21 (black on white).</summary>
    public static double Contrast(Color a, Color b)
    {
        double first = Luminance(a);
        double second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <summary>Pure black or pure white, whichever reads better on <paramref name="background"/>: always at least 4.58:1, which
    /// is the worst case (a mid grey), so it clears WCAG's 4.5:1 for text on any colour at all.</summary>
    public static Color ReadableOn(Color background) =>
        Contrast(Color.White, background) >= Contrast(Color.Black, background) ? Color.White : Color.Black;

    /// <summary>
    /// The colour, moved toward black on a light background or white on a dark one, by the least amount that gives it
    /// <paramref name="minimum"/>:1 against <paramref name="background"/>; unchanged if it already has enough. It is mixed toward the
    /// extreme, not replaced, so an accent stays recognisably the person's accent. WCAG asks 3:1 of a graphical object a person has to
    /// make out (a bar, a focus ring), 4.5:1 of text.
    /// </summary>
    public static Color EnsureContrast(Color colour, Color background, double minimum) => EnsureContrast(colour, minimum, background);

    /// <summary>As above for something that sits on several backgrounds (the panel's surface, a window's base, a card): the least movement
    /// that gives it <paramref name="minimum"/>:1 against every one. The first background says which way to move, so the backgrounds of a
    /// theme must all be on one side of mid grey.</summary>
    public static Color EnsureContrast(Color colour, double minimum, params Color[] backgrounds)
    {
        bool Enough(Color candidate) => backgrounds.All(background => Contrast(candidate, background) >= minimum);

        if (Enough(colour))
        {
            return colour;
        }

        Color target = Luminance(backgrounds[0]) > 0.5 ? Color.Black : Color.White;
        for (int step = 1; step <= 20; step++)
        {
            Color candidate = Mix(colour, target, step / 20.0);
            if (Enough(candidate))
            {
                return candidate;
            }
        }

        return target;
    }

    /// <summary><paramref name="colour"/> drawn over an opaque <paramref name="background"/>: what the eye gets.</summary>
    public static Color Over(Color colour, Color background) => Mix(background, Color.FromArgb(colour.R, colour.G, colour.B), colour.A / 255.0);

    /// <summary>The colour with <paramref name="alpha"/> (0 clear to 255 opaque) for its opacity.</summary>
    public static Color WithAlpha(Color colour, int alpha) => Color.FromArgb(alpha, colour);

    /// <summary><paramref name="from"/> moved <paramref name="amount"/> (0-1) of the way to <paramref name="to"/>, opaque.</summary>
    public static Color Mix(Color from, Color to, double amount) => Color.FromArgb(
        (int)Math.Round(from.R + ((to.R - from.R) * amount)),
        (int)Math.Round(from.G + ((to.G - from.G) * amount)),
        (int)Math.Round(from.B + ((to.B - from.B) * amount)));
}

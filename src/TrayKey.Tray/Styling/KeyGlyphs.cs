// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;

namespace TrayKey.Tray.Styling;

/// <summary>Lays out a key code as paths: the letter, then a sharp or flat, then a minor key's "m". Segoe UI and Segoe UI Variable have ♯ but
/// no ♭: drawn from them, a flat falls back to another font and comes out thin, small and after a gap, and a tile with one looked
/// unlike its neighbours. Segoe UI Symbol has both, so both come from it, thickened to match the bold letter; nothing here is drawn
/// from a font that lacks the glyph, so nothing falls back.</summary>
internal static class KeyGlyphs
{
    public const string Idle = "♪";

    private const float AccidentalScale = 0.66f;    // of the letter's em
    private const float NameAccidentalScale = 0.8f;  // in the panel's title, where the sign has room and the letters are large
    private const float MinorScale = 0.56f;
    private const float Thicken = 0.045f;           // the stroke round the accidental, in letter ems
    private const float Gap = 0.035f;               // after the letter, in letter ems; 0.6 of it after the accidental
    private const float ReferenceEm = 100f;         // paths are unhinted, so ink scales exactly with the em

    // A tile shows one code beside others of its notation, so they all share one size; the tray icon is alone.
    private const float SharedWidth = 0.86f, SharedCap = 0.46f;
    private const float AloneWidth = 0.96f, AloneCap = 0.62f;
    private const float NoteHeight = 0.6f;

    private static readonly FontFamily Letters = new(Typeface.Display);
    private static readonly FontFamily Symbols =
        FontFamily.Families.Any(f => f.Name == "Segoe UI Symbol") ? new FontFamily("Segoe UI Symbol") : Letters;
    private static readonly Dictionary<(KeyNotationStyle, int), float> SharedEms = [];

    /// <summary>The letter size, in pixels, at which the widest code of <paramref name="notation"/> fits a tile of <paramref name="size"/>
    /// pixels.</summary>
    public static float SharedEm(KeyNotationStyle notation, int size)
    {
        lock (SharedEms)
        {
            if (!SharedEms.TryGetValue((notation, size), out float em))
            {
                em = Fit(
                    Enumerable.Range(0, MusicalKey.Count).Select(i => KeyNames.Code(MusicalKey.FromIndex(i), notation)),
                    size,
                    SharedWidth,
                    SharedCap);
                SharedEms[(notation, size)] = em;
            }

            return em;
        }
    }

    /// <summary>The largest letter size at which just <paramref name="code"/> fits a tile of <paramref name="size"/> pixels: for the tray
    /// icon, which is never beside another tile.</summary>
    public static float AloneEm(string code, int size) => Fit([code], size, AloneWidth, AloneCap);

    public static KeyGlyphRun Compose(string code, float em) => Compose(code, em, AccidentalScale);

    /// <summary>A key's name as the panel's title writes it ("D♭ major", "Fa♯ menor"): the tonic's word as in a tile, its accidental a little
    /// larger and after the whole word, then the mode in the same bold face, a space away. All paths, so the whole line is antialiased
    /// alike and the flat has the letter's weight.</summary>
    public static KeyGlyphRun ComposeName(KeyName name, float em)
    {
        KeyGlyphRun run = Compose(name.Tonic, name.Accidental, minorM: false, em, NameAccidentalScale);
        RectangleF word = InkOf(name.Mode, Letters, FontStyle.Bold, em);
        Add(run.Solid, name.Mode, Letters, FontStyle.Bold, em, x: run.Ink.Right + (0.28f * em) - word.Left, baseline: 0);
        return run;
    }

    private static KeyGlyphRun Compose(string code, float em, float accidentalScale)
    {
        // A Camelot or Open Key code ("8A", "12B", "1m") is one run of the bold face: none of its glyphs falls back.
        if (code.Length == 0 || code[0] is < 'A' or > 'G')
        {
            float capTop = InkOf("H", Letters, FontStyle.Bold, em).Top;
            var solid = new GraphicsPath();
            Add(solid, code, Letters, FontStyle.Bold, em, x: 0, baseline: 0);
            return new KeyGlyphRun(solid, new GraphicsPath(), 0, capTop);
        }

        char? sign = code.Length > 1 && code[1] is '♭' or '♯' ? code[1] : null;
        return Compose(code[..1], sign, code.EndsWith('m'), em, accidentalScale);
    }

    private static KeyGlyphRun Compose(string word, char? sign, bool minorM, float em, float accidentalScale)
    {
        float capTop = InkOf("H", Letters, FontStyle.Bold, em).Top;
        var solid = new GraphicsPath();
        var accidental = new GraphicsPath();
        float stroke = em * Thicken;

        RectangleF letters = Add(solid, word, Letters, FontStyle.Bold, em, x: 0, baseline: 0);
        float x = letters.Right + (Gap * em);

        if (sign is { } mark)
        {
            string text = mark.ToString();
            float size = em * accidentalScale;
            RectangleF ink = InkOf(text, Symbols, FontStyle.Regular, size);

            // Its ink top on the cap line, allowing for the half of the stroke that lies outside the outline.
            RectangleF placed = Add(accidental, text, Symbols, FontStyle.Regular, size,
                x: x - ink.Left + (stroke / 2), baseline: capTop - ink.Top + (stroke / 2));
            x = placed.Right + (stroke / 2) + (Gap * em * 0.6f);
        }

        if (minorM)
        {
            float size = em * MinorScale;
            RectangleF ink = InkOf("m", Letters, FontStyle.Bold, size);
            Add(solid, "m", Letters, FontStyle.Bold, size, x: x - ink.Left, baseline: 0);
        }

        return new KeyGlyphRun(solid, accidental, sign is null ? 0 : stroke, capTop);
    }

    /// <summary>
    /// A code at <paramref name="em"/>, centred in a square tile of <paramref name="size"/> pixels: by its ink across, and by the band
    /// between the baseline and the cap line up and down, so every tile of a row shares one baseline whether or not its code has an accidental.
    /// </summary>
    public static KeyGlyphRun Place(string code, float em, int size)
    {
        KeyGlyphRun run = Compose(code, em);
        run.Offset((size - run.Ink.Width) / 2 - run.Ink.Left, (size - run.CapTop) / 2);
        return run;
    }

    /// <summary>The baseline's distance below the top of a line of <paramref name="style"/> text at <paramref name="em"/>: where a label
    /// puts it.</summary>
    public static float Ascent(FontFamily family, FontStyle style, float em) => em * family.GetCellAscent(style) / family.GetEmHeight(style);

    public static KeyGlyphRun PlaceIdle(int size)
    {
        RectangleF reference = InkOf(Idle, Symbols, FontStyle.Regular, ReferenceEm);
        float em = ReferenceEm * Math.Min(NoteHeight * size / reference.Height, AloneWidth * size / reference.Width);
        var solid = new GraphicsPath();
        RectangleF ink = Add(solid, Idle, Symbols, FontStyle.Regular, em, x: 0, baseline: 0);
        var run = new KeyGlyphRun(solid, new GraphicsPath(), 0, ink.Top);
        run.Offset((size - ink.Width) / 2 - ink.Left, (size - ink.Height) / 2 - ink.Top);
        return run;
    }

    private static float Fit(IEnumerable<string> codes, int size, float widthShare, float capShare)
    {
        float widest = 0;
        float cap = 0;
        foreach (string code in codes)
        {
            using KeyGlyphRun run = Compose(code, ReferenceEm);
            widest = Math.Max(widest, run.Ink.Width);
            cap = Math.Max(cap, -run.CapTop);
        }

        return ReferenceEm * Math.Min(widthShare * size / widest, capShare * size / cap);
    }

    private static RectangleF Add(GraphicsPath target, string text, FontFamily family, FontStyle style, float em, float x, float baseline)
    {
        using var piece = new GraphicsPath();
        piece.AddString(text, family, (int)style, em, new PointF(x, baseline - Ascent(family, style, em)), StringFormat.GenericTypographic);
        RectangleF ink = piece.PointCount > 0 ? piece.GetBounds() : RectangleF.Empty;
        target.AddPath(piece, connect: false);
        return ink;
    }

    private static RectangleF InkOf(string text, FontFamily family, FontStyle style, float em)
    {
        using var scratch = new GraphicsPath();
        return Add(scratch, text, family, style, em, x: 0, baseline: 0);
    }
}

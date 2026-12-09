// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The key tiles: every code of a notation is drawn at one size, sharps and flats sit against the letter on its cap
/// line, and no glyph is ever taken from a font that lacks it. GDI+ needs no window to draw a path, so these run
/// anywhere.
/// </summary>
public static partial class KeyGlyphsTests
{
    private static readonly KeyNotationStyle[] Notations = [KeyNotationStyle.Musical, KeyNotationStyle.Camelot, KeyNotationStyle.OpenKey];

    private static IEnumerable<string> CodesOf(KeyNotationStyle notation) =>
        Enumerable.Range(0, MusicalKey.Count).Select(i => KeyNames.Code(MusicalKey.FromIndex(i), notation));

    public static TheoryData<KeyNotationStyle, int> NotationsAndTileSizes()
    {
        var data = new TheoryData<KeyNotationStyle, int>();
        foreach (KeyNotationStyle notation in Notations)
        {
            // 28 is a chip at 100 %, 56 a chip at 200 %, 72 the panel's tile at 100 %, 144 at 200 %.
            foreach (int size in new[] { 28, 56, 72, 144 })
            {
                data.Add(notation, size);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(NotationsAndTileSizes))]
    public static void EveryCode_OfEveryNotation_FitsItsTile_AtOneSize(KeyNotationStyle notation, int size)
    {
        float em = KeyGlyphs.SharedEm(notation, size);

        float? capHeight = null;
        foreach (string code in CodesOf(notation))
        {
            using KeyGlyphRun run = KeyGlyphs.Place(code, em, size);
            RectangleF ink = run.Ink;

            Assert.True(ink.Width <= (0.86f * size) + 0.5f, $"{code} is {ink.Width:F1} px wide in a {size} px tile");
            Assert.True(ink.Left >= 0 && ink.Right <= size, $"{code} leaves its tile sideways");
            Assert.True(ink.Top >= 0 && ink.Bottom <= size, $"{code} leaves its tile vertically");

            // One size, so one cap height and one baseline: no tile looks larger than the one beside it.
            capHeight ??= -run.CapTop;
            Assert.Equal(capHeight.Value, -run.CapTop, 0.5);
            Assert.Equal((size - run.CapTop) / 2, run.Baseline, 0.5);
        }
    }

    [Fact]
    public static void TheAccidental_SitsOnTheCapLine_BetweenTheLetterAndTheM()
    {
        const float em = 85f;
        using KeyGlyphRun flat = KeyGlyphs.Compose("B♭", em);
        using KeyGlyphRun flatMinor = KeyGlyphs.Compose("B♭m", em);

        RectangleF letter = flat.Solid.GetBounds();
        RectangleF accidental = RectangleF.Inflate(flat.Accidental.GetBounds(), flat.StrokeWidth / 2, flat.StrokeWidth / 2);

        // Its ink top (the stroke included) is on the cap line, like a flat in a chord chart...
        Assert.Equal(flat.CapTop, accidental.Top, 1.0);
        Assert.True(flat.StrokeWidth > 0);

        // ...to the right of the letter's ink, and close to it: a gap is what makes a flat look detached...
        Assert.True(accidental.Left > letter.Right, "the accidental is after the letter");
        Assert.True(accidental.Left - letter.Right < 0.15f * em, "and close against it");

        // ...and a minor key's "m" comes after the accidental's ink.
        Assert.True(flatMinor.Solid.GetBounds().Right > accidental.Right, "the m is after the accidental");
    }

    [Fact]
    public static void ANaturalKey_HasNoAccidental_AndAMajorKeyNoM()
    {
        using KeyGlyphRun natural = KeyGlyphs.Compose("A", 85f);
        using KeyGlyphRun minor = KeyGlyphs.Compose("Am", 85f);

        Assert.Equal(0, natural.Accidental.PointCount);
        Assert.Equal(0, natural.StrokeWidth);
        Assert.True(minor.Solid.GetBounds().Width > natural.Solid.GetBounds().Width, "Am is wider than A: it has its m");
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public static void TheTrayIcon_IsFittedAlone_AtLeastAsLargeAsAShareableTile_AndStillFits(int size)
    {
        float shared = KeyGlyphs.SharedEm(KeyNotationStyle.Musical, size);

        foreach (string code in CodesOf(KeyNotationStyle.Musical))
        {
            float alone = KeyGlyphs.AloneEm(code, size);
            using KeyGlyphRun run = KeyGlyphs.Place(code, alone, size);

            Assert.True(alone >= shared - 0.001f, $"{code} alone ({alone:F1}) is smaller than the shared size ({shared:F1})");
            Assert.True(run.Ink.Width <= (0.96f * size) + 0.5f, $"{code} is {run.Ink.Width:F1} px wide in a {size} px icon");
            Assert.True(-run.CapTop <= (0.62f * size) + 0.5f, $"{code} is too tall for a {size} px icon");
        }
    }

    [Fact]
    public static void TheIdleNote_IsCentredByItsInk_InsideItsTile()
    {
        using KeyGlyphRun note = KeyGlyphs.PlaceIdle(72);
        RectangleF ink = note.Ink;

        Assert.True(ink.Width > 0 && ink.Height > 0, "the note is drawn");
        Assert.Equal(36, ink.Left + (ink.Width / 2), 0.5);
        Assert.Equal(36, ink.Top + (ink.Height / 2), 0.5);
    }

    [Fact]
    public static void TheAccidentalFont_HasEverySignItDraws_AndTheLetterFontDoesNotHaveTheFlat()
    {
        Assert.SkipUnless(FontFamily.Families.Any(f => f.Name == "Segoe UI Symbol"), "Segoe UI Symbol is not installed here.");

        Assert.True(HasGlyphs("Segoe UI Symbol", "♭♯♪"), "Segoe UI Symbol has the flat, the sharp and the note");

        // The reason for the whole recipe: the display face has ♯ but not ♭, so a flat set in it falls back to another
        // font (GraphicsPath.AddString falls back too, and draws a plausible flat, so the shape cannot show this).
        // If a Windows update ever adds it, this says so.
        Assert.False(HasGlyphs(Typeface.Display, "♭"), $"{Typeface.Display} has no flat sign");
    }

    private static bool HasGlyphs(string family, string text)
    {
        using var font = new Font(family, 20, GraphicsUnit.Pixel);
        IntPtr device = CreateCompatibleDC(IntPtr.Zero);
        IntPtr handle = font.ToHfont();
        try
        {
            IntPtr previous = SelectObject(device, handle);
            ushort[] indices = new ushort[text.Length];
            uint result = GetGlyphIndicesW(device, text, text.Length, indices, MarkNonexistingGlyphs);
            SelectObject(device, previous);
            return result != GdiError && indices.All(index => index != NoGlyph);
        }
        finally
        {
            DeleteObject(handle);
            DeleteDC(device);
        }
    }

    private const uint MarkNonexistingGlyphs = 1;
    private const uint GdiError = 0xFFFFFFFF;
    private const ushort NoGlyph = 0xFFFF;

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr CreateCompatibleDC(IntPtr device);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr SelectObject(IntPtr device, IntPtr handle);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr handle);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr device);

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetGlyphIndicesW(IntPtr device, string text, int count, [Out] ushort[] indices, uint flags);
}

/// <summary>The panel's title: a key's name drawn from paths, and plain words for anything that is not a key.</summary>
public class KeyNameLabelTests
{
    private static readonly MusicalKey BFlatMinor = KeyNotation.Parse("B♭ minor");

    private static KeyName English(MusicalKey key) => KeyNames.Name(key, KeyNameLanguage.English);

    private static KeyName Spanish(MusicalKey key) => KeyNames.Name(key, KeyNameLanguage.Spanish);

    [Fact]
    public void AKeyName_KeepsItsPlainWords_ForTheLayout_AndSaysItsAccidentalInWords_ForTheScreenReader()
    {
        using var label = new KeyNameLabel();

        label.ShowKey(English(BFlatMinor));

        Assert.Equal("B♭ minor", label.Text);
        Assert.Equal("B flat minor", label.AccessibilityObject.Name);     // not left to the voice to read ♭
    }

    [Fact]
    public void ASpanishName_IsTheScreensForm_AndNarratorGetsBemol()
    {
        using var label = new KeyNameLabel();

        label.ShowKey(Spanish(BFlatMinor));

        Assert.Equal("Si♭ menor", label.Text);
        Assert.Equal("Si bemol menor", label.AccessibilityObject.Name);
    }

    [Fact]
    public void AMessageAfterAKey_GoesBackToTheTextsOwnName()
    {
        using var label = new KeyNameLabel();
        label.ShowKey(Spanish(BFlatMinor));

        label.ShowMessage("Nothing playing");

        Assert.Equal("Nothing playing", label.Text);
        Assert.Equal("Nothing playing", label.AccessibilityObject.Name);
    }

    [Fact]
    public void AMessage_IsAnOrdinaryLabel_WithItsOwnSize()
    {
        using var label = new KeyNameLabel { Font = Typeface.Of(Typeface.Subtitle, FontStyle.Bold) };
        using var plain = new Label { AutoSize = true, Font = Typeface.Of(Typeface.Subtitle, FontStyle.Bold), Text = "Nothing playing" };

        label.ShowMessage("Nothing playing");

        Assert.Equal(plain.PreferredSize, label.PreferredSize);
    }

    [Fact]
    public void TheTitleIsAsWideAsWhatItDraws_AndAsTallAsALine()
    {
        using var label = new KeyNameLabel { Font = Typeface.Of(Typeface.Title, FontStyle.Bold) };
        using var plain = new Label { AutoSize = true, Font = label.Font, Text = "B♭ minor" };
        label.ShowKey(English(BFlatMinor));

        Size size = label.PreferredSize;

        using KeyGlyphRun name = KeyGlyphs.ComposeName(English(BFlatMinor), label.Font.SizeInPoints * label.DeviceDpi / 72f);
        Assert.True(size.Width >= Math.Ceiling(name.Ink.Right), "nothing it draws is cut off");
        Assert.True(size.Width <= name.Ink.Right + 4, "and it is not padded wider than that");
        Assert.Equal(plain.PreferredSize.Height, size.Height);
    }

    [Fact]
    public void AKeysTitle_IsOneLineHigh_WhateverWidthALayoutOffersIt_EvenOneNarrowerThanItsPlainWords()
    {
        // A layout that sizes a column by its widest line offers a key's name the width the glyphs draw it in, which is a little less than the
        // plain words measure: the plain words would wrap there, and the title, drawn on one line, would be left twice as tall.
        using var label = new KeyNameLabel { Font = Typeface.Of(Typeface.Title, FontStyle.Bold), MaximumSize = new Size(400, 0) };
        label.ShowKey(English(BFlatMinor));
        Size alone = label.GetPreferredSize(Size.Empty);

        foreach (int width in new[] { 1, alone.Width - 6, alone.Width, alone.Width + 1, 400, 4000 })
        {
            Assert.Equal(alone.Height, label.GetPreferredSize(new Size(width, 0)).Height);
        }
    }

    [Fact]
    public void TheFlatInATitle_IsLargerThanInATile_ButStillBelowTheLetter()
    {
        const float em = 28f;
        using KeyGlyphRun tile = KeyGlyphs.Compose("B♭", em);
        using KeyGlyphRun title = KeyGlyphs.ComposeName(English(BFlatMinor), em);

        Assert.True(title.Accidental.GetBounds().Height > tile.Accidental.GetBounds().Height, "the sign has more room in the title");
        Assert.True(title.Accidental.GetBounds().Height < -title.CapTop, "but stays smaller than the capital next to it");
    }

    [Fact]
    public void ASpanishTitle_IsAsWideAsWhatItDraws_WithItsLongerTonic()
    {
        using var label = new KeyNameLabel { Font = Typeface.Of(Typeface.Title, FontStyle.Bold) };
        label.ShowKey(Spanish(KeyNotation.Parse("F♯ minor")));

        Size size = label.PreferredSize;

        using KeyGlyphRun name = KeyGlyphs.ComposeName(Spanish(KeyNotation.Parse("F♯ minor")), label.Font.SizeInPoints * label.DeviceDpi / 72f);
        Assert.True(size.Width >= Math.Ceiling(name.Ink.Right), "nothing it draws is cut off");
        Assert.True(size.Width <= name.Ink.Right + 4, "and it is not padded wider than that");
    }

    [Fact]
    public void TheSharpOfAWordedTonic_SitsRightOfTheWholeWord_NotOfItsFirstLetter()
    {
        // "Fa♯": the sign belongs after "Fa", so it lands about an "a" further right than after the bare "F" of "F♯". The "a" is
        // measured in the same face, so the test holds whichever font the machine falls back to; a pair kerning can take a little
        // off the whole letter's width, and its advance puts a little back.
        const float em = 40f;
        using KeyGlyphRun fa = KeyGlyphs.ComposeName(Spanish(KeyNotation.Parse("F♯ major")), em);
        using KeyGlyphRun f = KeyGlyphs.ComposeName(English(KeyNotation.Parse("F♯ major")), em);
        using KeyGlyphRun a = KeyGlyphs.Compose("a", em);

        float shift = fa.Accidental.GetBounds().Left - f.Accidental.GetBounds().Left;

        Assert.InRange(shift, 0.85f * a.Ink.Width, 1.5f * a.Ink.Width);
        Assert.True(fa.Ink.Width > f.Ink.Width + (0.85f * a.Ink.Width), "the whole title is wider by the extra letter");
    }

    [Fact]
    public void ANaturalWordedTonic_HasNoAccidental_AndTheModeFollowsTheWholeWord()
    {
        const float em = 40f;
        using KeyGlyphRun sol = KeyGlyphs.ComposeName(Spanish(KeyNotation.Parse("G major")), em);
        using KeyGlyphRun g = KeyGlyphs.ComposeName(English(KeyNotation.Parse("G major")), em);

        Assert.Equal(0, sol.Accidental.PointCount);
        Assert.True(sol.Ink.Width > g.Ink.Width, "'Sol mayor' is longer than 'G major'");
        Assert.InRange(sol.Ink.Left, 0f, 0.12f * em);     // the letter's own side bearing, nothing more
    }

    [Fact]
    public void EveryName_InEveryLanguage_StartsAtTheLeft_AndHasItsAccidentalOnlyWhenItHasOne()
    {
        foreach (KeyNameLanguage language in Enum.GetValues<KeyNameLanguage>())
        {
            foreach (MusicalKey key in MusicalKey.All())
            {
                using KeyGlyphRun run = KeyGlyphs.ComposeName(KeyNames.Name(key, language), 28f);

                Assert.Equal(KeyNames.Name(key, language).Accidental is not null, run.Accidental.PointCount > 0);
                Assert.True(run.Ink.Left is >= 0f and < 0.12f * 28f, $"{language} {key.Index}: starts at {run.Ink.Left}");
                Assert.True(run.CapTop < 0, $"{language} {key.Index}");
            }
        }
    }
}

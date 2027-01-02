// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>A chord the app is unsure of: drawn with a dashed frame, spoken and given in its tooltip as unsure, and explained
/// by a line under the timeline that shows only while the song has one.</summary>
[Collection(WindowsCollection.Name)]
public sealed class ChordUnsureTests
{
    private static readonly Chord Am = new(9, ChordQuality.Minor);
    private static readonly Chord F = new(5, ChordQuality.Major);

    /// <summary>Four blocks of 4 s: sure (0.9), just under the level, exactly at it, and unsure with no chord at all.</summary>
    private static readonly ChordSegment[] Mixed =
    [
        new(0, 4, Am, 0.9),
        new(4, 8, F, ChordSegments.UnsureBelow - 0.01),
        new(8, 12, Am, ChordSegments.UnsureBelow),
        new(12, 16, null, 0.1),
    ];

    public static TheoryData<bool> Themes => new() { false, true };

    private static ChordTimeline Made(ThemePalette? palette = null)
    {
        var timeline = new ChordTimeline { Width = 800, Height = 200 };
        timeline.Palette = palette ?? WindowsTheme.Of(dark: false);
        timeline.Set(Mixed, 16, new MusicalKey(9, KeyMode.Minor), Accidentals.Automatic);
        return timeline;
    }

    private static AnalysisWindow Window() => OffScreen.Shown(new AnalysisWindow(
        new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { }),
        null,
        () => true));

    private static T Find<T>(Control root, string name)
        where T : Control => (T)root.Controls.Find(name, searchAllChildren: true).Single();

    private static SongReport Report(params ChordSegment[] chords) => SnapshotRunner.AnalysisReport() with { Chords = chords };

    [Fact]
    public void AChordUnderTheLevel_IsSpokenAndTipped_AsUnsure_AndOneAtTheLevelIsNot()
    {
        using ChordTimeline timeline = Made();

        Assert.Equal("A minor, from 0:00 to 0:04", timeline.SpokenName(0));
        Assert.Equal("F major, from 0:04 to 0:08, unsure", timeline.SpokenName(1));
        Assert.Equal("A minor, from 0:08 to 0:12", timeline.SpokenName(2));
        Assert.Equal("F · 0:04.0 to 0:08.0 · unsure", timeline.TipFor(1));
        Assert.Equal("Am · 0:08.0 to 0:12.0", timeline.TipFor(2));
    }

    [Fact]
    public void AStretchWithNoChord_IsNotCalledUnsure()
    {
        using ChordTimeline timeline = Made();

        Assert.DoesNotContain("unsure", timeline.SpokenName(3));
        Assert.DoesNotContain("unsure", timeline.TipFor(3));
        Assert.False(timeline.IsUnsure(3));
    }

    [Fact]
    public void TheUnsureCount_CountsTheBlocksTheTimelineDrawsDashed()
    {
        using ChordTimeline timeline = Made();

        Assert.Equal(1, timeline.UnsureCount);
        Assert.True(timeline.IsUnsure(1));
        Assert.False(timeline.IsUnsure(0));
        Assert.False(timeline.IsUnsure(2));
    }

    [Fact]
    public void TheSpokenWordAndTheTip_AreInSpanishInSpanish()
    {
        using ChordTimeline timeline = Made();
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.EndsWith(", no es seguro", timeline.SpokenName(1));
            Assert.Equal("F · de 0:04.0 a 0:08.0 · no es seguro", timeline.TipFor(1));
        }
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void AnUnsureBlock_HasADashedFrameOnItsUsualFill_AndASureOneHasNone(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark);
        using ChordTimeline timeline = Made(palette: palette);
        using var bitmap = new Bitmap(timeline.Width, timeline.Height);

        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        // A row clear of the name (centred), the sounding bar and the selection ring: the dashed frame's own, and one well inside the block.
        int top = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight);
        int dashRow = top + timeline.LogicalToDeviceUnits(ChordTimeline.LogicalUnsureInset);
        int inside = top + timeline.LogicalToDeviceUnits(9);
        Color sureFill = ChordColours.FillOf(Am, palette);
        Color unsureFill = ChordColours.FillOf(F, palette);
        Color dash = ChordColours.NameOn(unsureFill);

        Assert.Equal(unsureFill.ToArgb(), bitmap.GetPixel(timeline.Geometry.XOf(6), inside).ToArgb());
        Assert.Equal(sureFill.ToArgb(), bitmap.GetPixel(timeline.Geometry.XOf(2), inside).ToArgb());
        Assert.Equal(sureFill.ToArgb(), bitmap.GetPixel(timeline.Geometry.XOf(10), inside).ToArgb());
        Assert.True(RowHas(bitmap, timeline, dashRow, 4.5, 7.5, dash), "dashes in the unsure block");
        Assert.True(RowHasOtherThan(bitmap, timeline, dashRow, 4.5, 7.5, dash), "gaps between the dashes");
        Assert.False(RowHas(bitmap, timeline, dashRow, 0.5, 3.5, ChordColours.NameOn(sureFill)), "no dash in a sure block");
        Assert.False(RowHas(bitmap, timeline, dashRow, 8.5, 11.5, ChordColours.NameOn(sureFill)), "none at the level either");
    }

    [Fact]
    public void InHighContrast_TheDashAloneMarksIt_OnTheFillEveryBlockHas()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;
        using ChordTimeline timeline = Made(palette: palette);
        using var bitmap = new Bitmap(timeline.Width, timeline.Height);

        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        int top = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight);
        int dashRow = top + timeline.LogicalToDeviceUnits(ChordTimeline.LogicalUnsureInset);
        int inside = top + timeline.LogicalToDeviceUnits(9);
        Color fill = ChordColours.FillOf(F, palette);
        Assert.Equal(fill.ToArgb(), bitmap.GetPixel(timeline.Geometry.XOf(6), inside).ToArgb());
        Assert.True(RowHas(bitmap, timeline, dashRow, 4.5, 7.5, ChordColours.NameOn(fill)), "dashes in the unsure block");
        Assert.True(RowHasOtherThan(bitmap, timeline, dashRow, 4.5, 7.5, ChordColours.NameOn(fill)), "gaps between the dashes");
    }

    private static bool RowHas(Bitmap bitmap, ChordTimeline timeline, int row, double fromSeconds, double toSeconds, Color colour) =>
        Row(bitmap, timeline, row, fromSeconds, toSeconds).Any(pixel => pixel.ToArgb() == colour.ToArgb());

    private static bool RowHasOtherThan(Bitmap bitmap, ChordTimeline timeline, int row, double fromSeconds, double toSeconds, Color colour) =>
        Row(bitmap, timeline, row, fromSeconds, toSeconds).Any(pixel => pixel.ToArgb() != colour.ToArgb());

    /// <summary>The pixels along <paramref name="row"/> between two times; the stroke is centred on its row, so the pixel above counts too.</summary>
    private static IEnumerable<Color> Row(Bitmap bitmap, ChordTimeline timeline, int row, double fromSeconds, double toSeconds)
    {
        for (int y = row - 1; y <= row; y++)
        {
            for (int x = timeline.Geometry.XOf(fromSeconds); x < timeline.Geometry.XOf(toSeconds); x++)
            {
                yield return bitmap.GetPixel(x, y);
            }
        }
    }

    [Fact]
    public void TheLineUnderTheTimeline_ShowsOnlyWhileTheSongHasAnUnsureChord()
    {
        using AnalysisWindow window = Window();
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        var line = Find<Label>(window, "AnalysisChordsUnsure");

        window.ShowReport(Report(new ChordSegment(0, 5, Am, 0.9), new ChordSegment(5, 10, F, ChordSegments.UnsureBelow)));
        Assert.False(line.Visible);

        window.ShowReport(Report(new ChordSegment(0, 5, Am, 0.9), new ChordSegment(5, 10, F, ChordSegments.UnsureBelow - 0.01)));
        Assert.True(line.Visible);
        Assert.Equal("A dashed block is a chord the app is unsure of", line.Text);
        Assert.True(line.Height > 0 && line.Bottom <= line.Parent!.ClientSize.Height, "it has room inside the card");
    }

    [Fact]
    public void TheLine_IsInSpanish_InSpanish()
    {
        using AnalysisWindow window = Window();
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(Report(new ChordSegment(0, 5, Am, 0.2)));
        var line = Find<Label>(window, "AnalysisChordsUnsure");

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();
            Assert.Equal("Un bloque con borde discontinuo es un acorde del que la app no está segura", line.Text);
        }
    }
}

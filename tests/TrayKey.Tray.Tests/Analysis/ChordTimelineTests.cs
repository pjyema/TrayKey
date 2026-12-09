// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The timeline as a control: the keyboard reaches every block, and selecting one says so.</summary>
[Collection("Windows")]
public class ChordTimelineTests
{
    private static ChordTimeline Made(int count, out ChordSegment[] segments)
    {
        segments = [.. Enumerable.Range(0, count).Select(i => new ChordSegment(i * 4, (i + 1) * 4, new Chord(i % 12, ChordQuality.Major)))];
        var timeline = new ChordTimeline { Width = 800, Height = 80 };
        timeline.Set(segments, count * 4, new MusicalKey(0, KeyMode.Major), Accidentals.Automatic);
        return timeline;
    }

    [Fact]
    public void TheArrowKeysReachEveryBlockAndStopAtTheEnds()
    {
        using ChordTimeline timeline = Made(6, out _);
        var seen = new List<int>();
        timeline.SelectedChanged += (_, _) => seen.Add(timeline.SelectedIndex);
        for (int i = 0; i < 8; i++)
        {
            Assert.True(timeline.Press(Keys.Right));
        }

        Assert.Equal([0, 1, 2, 3, 4, 5], seen);
        timeline.Press(Keys.Home);
        Assert.Equal(0, timeline.SelectedIndex);
        timeline.Press(Keys.End);
        Assert.Equal(5, timeline.SelectedIndex);
        timeline.Press(Keys.Left);
        Assert.Equal(4, timeline.SelectedIndex);
    }

    [Fact]
    public void EnterAsksToSeekOnlyWithABlockSelected()
    {
        using ChordTimeline timeline = Made(3, out _);
        var asked = new List<double>();
        timeline.SeekRequested += (_, seconds) => asked.Add(seconds);
        timeline.Press(Keys.Enter);
        Assert.Empty(asked);
        timeline.Press(Keys.Right);
        timeline.Press(Keys.Enter);
        Assert.Single(asked);
    }

    [Fact]
    public void ABlockSelectedOffScreenIsScrolledIntoView()
    {
        using ChordTimeline timeline = Made(300, out _);
        timeline.Press(Keys.End);
        Assert.True(timeline.Geometry.OffsetSeconds > 0);
        Assert.True(timeline.Geometry.OffsetSeconds + timeline.Geometry.ViewSeconds >= 1200 - 0.01);
    }

    [Fact]
    public void OtherKeysAreLeftAlone() => Assert.False(Made(2, out _).Press(Keys.A));

    [Fact]
    public void ALongSong_PaintsIntoABitmapTheSizeOfTheControl_NotOfTheSong()
    {
        ChordTimeline timeline = Made(4000, out _);
        using var bitmap = new Bitmap(timeline.Width, timeline.Height);

        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        Assert.Equal(800, timeline.Width);
        Assert.Equal(800, bitmap.Width);
    }

    [Fact]
    public void TheTimeline_IsAListOfChords_ForAScreenReader()
    {
        using ChordTimeline timeline = Made(6, out _);
        AccessibleObject list = timeline.AccessibilityObject;

        Assert.Equal(AccessibleRole.List, list.Role);
        Assert.Equal(6, list.GetChildCount());
        AccessibleObject first = list.GetChild(0)!;
        Assert.Equal(AccessibleRole.ListItem, first.Role);
        Assert.Equal("C major, from 0:00 to 0:04", first.Name);

        timeline.Press(Keys.Right);
        timeline.Press(Keys.Right);

        AccessibleObject second = list.GetChild(1)!;
        Assert.Same(second, list.GetFocused());
        Assert.True(second.State.HasFlag(AccessibleStates.Selected) && second.State.HasFlag(AccessibleStates.Focused));
        Assert.False(first.State.HasFlag(AccessibleStates.Selected));
        var asked = new List<double>();
        timeline.SeekRequested += (_, seconds) => asked.Add(seconds);
        second.DoDefaultAction();
        Assert.Single(asked);
    }

    [Fact]
    public void ABlockOutsideTheView_IsOffscreenForAScreenReader()
    {
        using ChordTimeline timeline = Made(300, out _);

        Assert.False(timeline.AccessibilityObject.GetChild(0)!.State.HasFlag(AccessibleStates.Offscreen));
        Assert.True(timeline.AccessibilityObject.GetChild(299)!.State.HasFlag(AccessibleStates.Offscreen));
    }

    [Fact]
    public void TheFocusRing_IsTheAccentRing()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false);
        using ChordTimeline timeline = Made(6, out _);
        timeline.Palette = palette;
        timeline.FocusCueForTest = true;
        using var bitmap = new Bitmap(timeline.Width, timeline.Height);

        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        // A solid ring along the top edge of the block area (under the ruler), inset 2 logical pixels, and not the dotted rectangle the system draws.
        int inset = timeline.LogicalToDeviceUnits(2);
        int top = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight);
        for (int x = 4 * inset; x < timeline.Width - (4 * inset); x++)
        {
            Assert.Equal(palette.Accent.ToArgb(), bitmap.GetPixel(x, top + inset).ToArgb());
        }
    }

    private static int BlockRow(ChordTimeline timeline) => timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight) + 5;

    [Fact]
    public void AClickOnABlock_SelectsIt_ThenAsksToSeekToItsStart_NotToThePointPressed()
    {
        using ChordTimeline timeline = Made(6, out _);
        var seen = new List<string>();
        timeline.SelectedChanged += (_, _) => seen.Add("selected " + timeline.SelectedIndex);
        timeline.SeekRequested += (_, seconds) => seen.Add("seek " + seconds);

        timeline.MouseDownAt(MouseButtons.Left, new Point(timeline.Geometry.XOf(9.5), BlockRow(timeline)));      // the third block starts at 8 s

        Assert.Equal(["selected 2", "seek 8"], seen);
    }

    [Fact]
    public void ARightClick_OrAClickOnTheRuler_SeeksNothing()
    {
        using ChordTimeline timeline = Made(6, out _);
        int asked = 0;
        timeline.SeekRequested += (_, _) => asked++;

        timeline.MouseDownAt(MouseButtons.Right, new Point(timeline.Geometry.XOf(9.5), BlockRow(timeline)));
        timeline.MouseDownAt(MouseButtons.Left, new Point(timeline.Geometry.XOf(9.5), 2));

        Assert.Equal(0, asked);
        Assert.Equal(-1, timeline.SelectedIndex);
    }

    [Fact]
    public void ShiftEnter_AsksToPlayFromTheSelectedChord_AndPlainEnterSeeksToIt()
    {
        using ChordTimeline timeline = Made(6, out _);
        var played = new List<double>();
        var sought = new List<double>();
        timeline.PlayFromRequested += (_, seconds) => played.Add(seconds);
        timeline.SeekRequested += (_, seconds) => sought.Add(seconds);

        Assert.True(timeline.Press(Keys.Enter, shift: true));       // nothing is selected: it asks for nothing
        Assert.Empty(played);

        timeline.Press(Keys.Right);
        timeline.Press(Keys.Right);
        timeline.Press(Keys.Enter, shift: true);
        Assert.Equal([4.0], played);
        Assert.Empty(sought);

        timeline.Press(Keys.Enter);
        Assert.Equal([4.0], sought);
        Assert.Equal([4.0], played);
    }

    [Theory]
    [InlineData(Keys.Enter, true)]
    [InlineData(Keys.Enter | Keys.Shift, true)]
    [InlineData(Keys.Right, true)]
    [InlineData(Keys.Enter | Keys.Control, false)]
    [InlineData(Keys.A, false)]
    public void ShiftEnter_IsAKeyTheTimelineTakesForItself(Keys keyData, bool expected) =>
        Assert.Equal(expected, ChordTimeline.IsTimelineKey(keyData));

    [Fact]
    public void TheBlockThatHoldsThePlayhead_IsTheSoundingOne_AndOnlyAChangeIsSaid()
    {
        using ChordTimeline timeline = Made(6, out _);
        int said = 0;
        timeline.SoundingChanged += (_, _) => said++;
        Assert.Equal(-1, timeline.SoundingIndex);

        timeline.PlayheadSeconds = 9;
        Assert.Equal(2, timeline.SoundingIndex);
        Assert.Equal(1, said);

        timeline.PlayheadSeconds = 11;
        Assert.Equal(2, timeline.SoundingIndex);
        Assert.Equal(1, said);

        timeline.PlayheadSeconds = 12.5;
        Assert.Equal(3, timeline.SoundingIndex);
        Assert.Equal(2, said);

        timeline.PlayheadSeconds = -1;
        Assert.Equal(-1, timeline.SoundingIndex);
        Assert.Equal(3, said);
    }

    [Fact]
    public void TheSoundingBlock_HasABarAlongItsFoot_InTheNameColour_AndNoOtherBlockDoes()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false);
        using ChordTimeline timeline = Made(6, out ChordSegment[] chords);
        timeline.Height = 200;       // tall enough for the ruler, the blocks and the scroll bar at any scale
        timeline.Palette = palette;
        timeline.PlayheadSeconds = 9;
        using var bitmap = new Bitmap(timeline.Width, timeline.Height);

        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        // A row of the bar, which starts inside the selection's border; away from the playhead's line and from the name.
        int row = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight) + timeline.LogicalToDeviceUnits(44)
            - timeline.LogicalToDeviceUnits(ChordTimeline.LogicalSelectionClearance + 1);
        Color fill = ChordColours.FillOf(chords[2].Chord, palette);
        Assert.Equal(ChordColours.NameOn(fill).ToArgb(), bitmap.GetPixel(timeline.Geometry.XOf(11), row).ToArgb());
        Assert.Equal(ChordColours.FillOf(chords[1].Chord, palette).ToArgb(), bitmap.GetPixel(timeline.Geometry.XOf(6), row).ToArgb());
    }

    [Fact]
    public void ThePlayheadMovingWithinAPixel_RepaintsNothing_AndAPixelFurtherRepaintsTheStrips()
    {
        using ChordTimeline timeline = Made(6, out _);
        _ = timeline.Handle;      // a control with no window has nothing to invalidate
        double pixel = 1 / timeline.Geometry.DevicePixelsPerSecond;
        timeline.PlayheadSeconds = timeline.Geometry.TimeAt(100);
        var invalid = new List<Rectangle>();
        timeline.Invalidated += (_, e) => invalid.Add(e.InvalidRect);

        timeline.PlayheadSeconds = timeline.Geometry.TimeAt(100) + (0.2 * pixel);
        Assert.Empty(invalid);

        timeline.PlayheadSeconds = timeline.Geometry.TimeAt(100) + (3 * pixel);
        Assert.NotEmpty(invalid);
        Assert.All(invalid, rectangle => Assert.True(rectangle.Width < timeline.Width / 4, "only a strip round the line"));
    }

    [Fact]
    public void TheViewFollowsThePlayhead_UntilAPersonScrollsAway_AndAgainOnceItIsBackInView()
    {
        using ChordTimeline timeline = Made(300, out _);
        timeline.PlayheadSeconds = 100;
        Assert.True(timeline.Geometry.OffsetSeconds <= 100 && 100 <= timeline.Geometry.OffsetSeconds + timeline.Geometry.ViewSeconds);

        timeline.Wheel(-120 * 20, zoom: false, anchorX: 0);       // a person scrolls well ahead, leaving the playhead behind
        double held = timeline.Geometry.OffsetSeconds;
        Assert.True(held > 100 + timeline.Geometry.ViewSeconds);
        timeline.PlayheadSeconds = 101;
        timeline.PlayheadSeconds = 102;
        Assert.Equal(held, timeline.Geometry.OffsetSeconds);       // it does not snap back

        timeline.Wheel(120 * 20, zoom: false, anchorX: 0);        // and back: the playhead is in view again
        timeline.PlayheadSeconds = 103;
        timeline.PlayheadSeconds = 500;
        Assert.True(timeline.Geometry.OffsetSeconds <= 500 && 500 <= timeline.Geometry.OffsetSeconds + timeline.Geometry.ViewSeconds);
    }

    [Fact]
    public void AZoom_OrAKeyThatMovesTheSelection_ThatLeavesThePlayheadOutOfView_HoldsTheView()
    {
        using ChordTimeline timeline = Made(300, out _);
        timeline.PlayheadSeconds = 100;
        timeline.ZoomBy(9, timeline.Width - 1);       // about the right edge: the playhead, at the left, is out of view
        double held = timeline.Geometry.OffsetSeconds;
        Assert.True(100 < held);
        timeline.PlayheadSeconds = 101;
        Assert.Equal(held, timeline.Geometry.OffsetSeconds);

        timeline.RevealPlayhead();       // a seek: the person wants to see where the song is
        Assert.True(timeline.Geometry.OffsetSeconds <= 101 && 101 <= timeline.Geometry.OffsetSeconds + timeline.Geometry.ViewSeconds);

        timeline.Press(Keys.Home);       // the selection goes to the first chord, and the view with it
        Assert.Equal(0, timeline.Geometry.OffsetSeconds);
        timeline.PlayheadSeconds = 102;
        Assert.Equal(0, timeline.Geometry.OffsetSeconds);
    }

    [Fact]
    public void TheOutlinesPlayhead_IsDrawnInTheTextColour_AsTheOtherTwoAre()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false);
        Assert.NotEqual(palette.Text.ToArgb(), palette.Accent.ToArgb());
        using var wave = new WaveformStrip { Width = 400, Height = 80, Palette = palette };
        wave.Set(null, [], 100);
        wave.PlayheadSeconds = 50;
        using var bitmap = new Bitmap(wave.Width, wave.Height);

        wave.DrawToBitmap(bitmap, new Rectangle(0, 0, wave.Width, wave.Height));

        Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(200, 3).ToArgb());
    }

    /// <summary>A song of <paramref name="seconds"/> with a beat every half second and a chord every four seconds, in a window that has it.</summary>
    private static AnalysisWindow WindowWithBeats(double seconds = 274)
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { });
        AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, null, () => true));
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(duration: seconds, beats: true));
        return window;
    }

    private static ChordTimeline TimelineOf(AnalysisWindow window) =>
        (ChordTimeline)window.Controls.Find("AnalysisChordTimeline", searchAllChildren: true).Single();

    [Fact]
    public void ChangingBeatsPerBar_ChangesTheRulerAtOnce_WithNoClock()
    {
        using AnalysisWindow window = WindowWithBeats();
        ChordTimeline timeline = TimelineOf(window);
        IReadOnlyList<double> beats = SnapshotRunner.AnalysisReport(beats: true).BeatSeconds;
        Assert.Equal(BarGrid.Downbeats(beats, 4), timeline.DownbeatsForTest);

        window.SetBeatsPerBar(3);

        Assert.Equal(BarGrid.Downbeats(beats, 3), timeline.DownbeatsForTest);
        Assert.Equal(PlaybackFollow.None, window.Following);
        Assert.False(window.IsPlaying);
    }

    [Fact]
    public void WithNoBeats_ThereAreNoBars_AndTheBeatsBoxIsDisabledWithTheReason()
    {
        using AnalysisWindow window = WindowWithBeats();
        Assert.True(window.BeatsBox.Enabled);

        window.ShowReport(SnapshotRunner.AnalysisReport(beats: false));

        ChordTimeline timeline = TimelineOf(window);
        Assert.Empty(timeline.DownbeatsForTest);
        Assert.False(window.BeatsBox.Enabled);
        Assert.Equal(TrayKey.Tray.Resources.Strings.Analysis_NoBeats, window.BarsTipForTest);

        window.ShowReport(SnapshotRunner.AnalysisReport(beats: true));

        Assert.True(window.BeatsBox.Enabled);
        Assert.NotEmpty(timeline.DownbeatsForTest);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void TheRuler_PaintsOnlyTheBarsInView(int zoomSteps)
    {
        // 30 minutes with a beat every half second: 900 bars of four beats, of which a view of 800 pixels meets a few.
        using AnalysisWindow window = WindowWithBeats(1800);
        ChordTimeline timeline = TimelineOf(window);
        timeline.SetBounds(0, 0, 800, 80);
        for (int step = 0; step < zoomSteps; step++)
        {
            timeline.ZoomBy(1.25, 0);
        }

        using var bitmap = new Bitmap(timeline.Width, timeline.Height);
        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        double barWidth = 4 * 0.5 * timeline.Geometry.DevicePixelsPerSecond;
        Assert.True(timeline.RulerLinesDrawnForTest > 0);
        Assert.True(
            timeline.RulerLinesDrawnForTest <= (timeline.Width / barWidth) + 2,
            $"{timeline.RulerLinesDrawnForTest} lines for bars {barWidth:0.#} pixels wide in a view of {timeline.Width}");
        if (zoomSteps > 1)
        {
            Assert.Equal(TimelineGeometry.MaximumPixelsPerSecond, timeline.Geometry.PixelsPerSecond);
        }
    }

    [Fact]
    public void TheChordNameFont_IsMadeOncePerDpi()
    {
        using ChordTimeline timeline = Made(12, out _);
        using var bitmap = new Bitmap(timeline.Width, timeline.Height);

        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));
        int made = timeline.FontsMadeForTest;
        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));
        timeline.PlayheadSeconds = 3;
        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        Assert.True(made > 0);
        Assert.Equal(made, timeline.FontsMadeForTest);

        timeline.ScaleFonts(1.5f);       // a change of DPI: the fonts are made again, once
        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));
        timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

        Assert.Equal(made * 2, timeline.FontsMadeForTest);
    }

    [Fact]
    public void AChordIsSpelledByTheKeySectionItStartsIn_NotByTheSongsFirst()
    {
        MusicalKey flat = KeyNotation.Parse("A♭ major");
        MusicalKey sharp = KeyNotation.Parse("E major");
        ChordSegment[] segments =
        [
            new(10, 20, new Chord(8, ChordQuality.Major)),
            new(55, 65, new Chord(8, ChordQuality.Major)),       // starts in A flat major and runs into E major
            new(70, 80, new Chord(8, ChordQuality.Major)),
            new(80, 90, null),
        ];
        using var timeline = new ChordTimeline { Width = 800, Height = 80 };

        timeline.Set(segments, 100, flat, Accidentals.Automatic, sections: [new KeySection(0, 60, flat), new KeySection(60, 100, sharp)]);

        Assert.Equal(["A♭", "A♭", "G♯", "—"], Enumerable.Range(0, 4).Select(timeline.ChartName));
    }

    [Fact]
    public void WithNoSections_TheSongsKeySpellsEveryChord()
    {
        using var timeline = new ChordTimeline { Width = 800, Height = 80 };

        timeline.Set([new ChordSegment(0, 10, new Chord(8, ChordQuality.Major))], 10, KeyNotation.Parse("E major"), Accidentals.Automatic);

        Assert.Equal("G♯", timeline.ChartName(0));
    }

    [Theory]
    [InlineData(ChordQuality.Major, "F sharp major")]
    [InlineData(ChordQuality.Minor, "F sharp minor")]
    [InlineData(ChordQuality.Seventh, "F sharp seventh")]
    [InlineData(ChordQuality.MajorSeventh, "F sharp major seventh")]
    [InlineData(ChordQuality.MinorSeventh, "F sharp minor seventh")]
    [InlineData(ChordQuality.Sus2, "F sharp suspended second")]
    [InlineData(ChordQuality.Sus4, "F sharp suspended fourth")]
    [InlineData(ChordQuality.Diminished, "F sharp diminished")]
    [InlineData(ChordQuality.Augmented, "F sharp augmented")]
    public void EveryKindOfChord_IsReadAsThatKind_ByAScreenReader(ChordQuality quality, string expected)
    {
        using var timeline = new ChordTimeline { Width = 800, Height = 80 };
        timeline.Set([new ChordSegment(0, 4, new Chord(6, quality))], 4, KeyNotation.Parse("D major"), Accidentals.Automatic);

        Assert.Equal(expected + ", from 0:00 to 0:04", timeline.AccessibilityObject.GetChild(0)!.Name);
    }

    [Theory]
    [InlineData(ChordQuality.Major, "Fa sostenido mayor")]
    [InlineData(ChordQuality.Minor, "Fa sostenido menor")]
    [InlineData(ChordQuality.Seventh, "Fa sostenido séptima")]
    [InlineData(ChordQuality.MajorSeventh, "Fa sostenido séptima mayor")]
    [InlineData(ChordQuality.MinorSeventh, "Fa sostenido menor séptima")]
    [InlineData(ChordQuality.Sus2, "Fa sostenido con segunda suspendida")]
    [InlineData(ChordQuality.Sus4, "Fa sostenido con cuarta suspendida")]
    [InlineData(ChordQuality.Diminished, "Fa sostenido disminuido")]
    [InlineData(ChordQuality.Augmented, "Fa sostenido aumentado")]
    public void EveryKindOfChord_IsReadAsThatKind_InSpanishToo(ChordQuality quality, string expected)
    {
        using var timeline = new ChordTimeline { Width = 800, Height = 80 };
        timeline.Set([new ChordSegment(0, 4, new Chord(6, quality))], 4, KeyNotation.Parse("D major"), Accidentals.Automatic);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.StartsWith(expected + ",", timeline.AccessibilityObject.GetChild(0)!.Name, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThePointerOverABlock_RaisesHoveredChangedOnlyWhenTheBlockChanges()
    {
        using ChordTimeline timeline = Made(4, out _);
        int y = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight + 10);
        var seen = new List<int>();
        timeline.HoveredChanged += (_, _) => seen.Add(timeline.HoveredIndex);

        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(1), y));
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(2), y));
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(5), y));
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(5.5), y));
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(5.5), 0));
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(5.5), 0));

        Assert.Equal([0, 1, -1], seen);
        Assert.Equal(-1, timeline.HoveredIndex);
    }

    [Fact]
    public void ABlocksTip_NamesTheChordAndTheTimesToATenth()
    {
        using ChordTimeline timeline = Made(3, out _);

        Assert.Equal("C♯ · 0:04.0 to 0:08.0", timeline.TipFor(1));
    }

    [Fact]
    public void ViewChanged_IsRaisedOnceWhenTheOffsetOrTheSecondsInViewChange_AndNeverWhenTheyDoNot()
    {
        using ChordTimeline timeline = Made(300, out ChordSegment[] segments);
        int raised = 0;
        timeline.ViewChanged += (_, _) => raised++;

        timeline.Wheel(-120, zoom: false, anchorX: 0);       // a scroll
        Assert.Equal(1, raised);
        timeline.ZoomBy(1.25, 0);                             // a zoom
        Assert.Equal(2, raised);
        timeline.SetBounds(0, 0, 600, 80);                    // a resize: fewer seconds in view
        Assert.Equal(3, raised);
        timeline.Set(segments, 1100, new MusicalKey(0, KeyMode.Major), Accidentals.Automatic);       // a new song: back at its start
        Assert.Equal(4, raised);

        raised = 0;
        timeline.Wheel(120, zoom: false, anchorX: 0);         // scrolled left at the start: nowhere to go
        Assert.Equal(0, raised);
        timeline.ZoomBy(1000, 0);                             // to the greatest zoom: that one is a change
        Assert.Equal(1, raised);
        timeline.ZoomBy(1.25, 0);                             // and no further
        timeline.Palette = WindowsTheme.Of(dark: true);
        timeline.PlayheadSeconds = 0.5;                       // in view: the view stays
        Assert.Equal(1, raised);
    }

    [Fact]
    public void ViewChanged_IsRaisedWhenThePlayheadMovesTheView_AndSaysWhereItWent()
    {
        using ChordTimeline timeline = Made(300, out _);
        double offset = -1;
        double seconds = -1;
        timeline.ViewChanged += (_, _) => (offset, seconds) = (timeline.Geometry.OffsetSeconds, timeline.Geometry.ViewSeconds);

        timeline.PlayheadSeconds = 700;

        Assert.True(offset >= 0 && offset <= 700 && 700 <= offset + seconds, "the view the event was raised for has the playhead in it");
        Assert.Equal(timeline.Geometry.OffsetSeconds, offset);
    }

    [Theory]
    [InlineData(Keys.Control | Keys.Oemplus)]
    [InlineData(Keys.Control | Keys.Add)]
    [InlineData(Keys.Control | Keys.Shift | Keys.Oemplus)]       // the plus of a layout that makes it with Shift
    public void CtrlPlus_ZoomsInOneStep(Keys keyData)
    {
        using ChordTimeline timeline = Made(300, out _);
        double before = timeline.Geometry.PixelsPerSecond;

        Assert.True(timeline.ZoomKey(keyData));

        Assert.Equal(before * 1.25, timeline.Geometry.PixelsPerSecond, 6);
    }

    [Theory]
    [InlineData(Keys.Control | Keys.OemMinus)]
    [InlineData(Keys.Control | Keys.Subtract)]
    public void CtrlMinus_ZoomsOutOneStep(Keys keyData)
    {
        using ChordTimeline timeline = Made(300, out _);
        double before = timeline.Geometry.PixelsPerSecond;

        Assert.True(timeline.ZoomKey(keyData));

        Assert.Equal(before / 1.25, timeline.Geometry.PixelsPerSecond, 6);
    }

    [Theory]
    [InlineData(Keys.Oemplus)]
    [InlineData(Keys.OemMinus)]
    [InlineData(Keys.D0)]
    [InlineData(Keys.Control | Keys.A)]
    [InlineData(Keys.Control | Keys.Alt | Keys.Oemplus)]
    [InlineData(Keys.Control | Keys.Shift | Keys.D0)]
    public void OtherKeys_ZoomNothing(Keys keyData)
    {
        using ChordTimeline timeline = Made(300, out _);
        double before = timeline.Geometry.PixelsPerSecond;

        Assert.False(timeline.ZoomKey(keyData));

        Assert.Equal(before, timeline.Geometry.PixelsPerSecond);
    }

    [Fact]
    public void TheKeyboardZoom_KeepsThePlayheadWhereItIs_WhenItIsInView()
    {
        using ChordTimeline timeline = Made(300, out _);
        timeline.ZoomBy(2, 0);
        timeline.PlayheadSeconds = 3;
        int at = timeline.Geometry.XOf(3);
        Assert.InRange(at, 1, timeline.Width - 2);

        timeline.ZoomKey(Keys.Control | Keys.Oemplus);

        Assert.InRange(timeline.Geometry.XOf(3), at - 1, at + 1);
        timeline.ZoomKey(Keys.Control | Keys.OemMinus);
        Assert.InRange(timeline.Geometry.XOf(3), at - 1, at + 1);
    }

    [Fact]
    public void TheKeyboardZoom_KeepsTheMiddleOfTheView_WhenThePlayheadIsNotInView()
    {
        using ChordTimeline timeline = Made(300, out _);
        timeline.Wheel(-120 * 4, zoom: false, anchorX: 0);       // a little way into the song, with no playhead
        Assert.True(timeline.Geometry.OffsetSeconds > 0);
        int middle = timeline.Geometry.ViewWidth / 2;
        double under = timeline.Geometry.TimeAt(middle);

        timeline.ZoomKey(Keys.Control | Keys.Oemplus);
        Assert.InRange(timeline.Geometry.TimeAt(middle), under - 0.05, under + 0.05);

        timeline.PlayheadSeconds = 100;                          // then one that a scroll leaves well behind
        timeline.Wheel(-120 * 20, zoom: false, anchorX: 0);
        Assert.True(100 + timeline.Geometry.ViewSeconds < timeline.Geometry.OffsetSeconds);
        under = timeline.Geometry.TimeAt(middle);
        timeline.ZoomKey(Keys.Control | Keys.OemMinus);
        Assert.InRange(timeline.Geometry.TimeAt(middle), under - 0.05, under + 0.05);
    }

    [Fact]
    public void CtrlZero_ShowsTheWholeSong_ToItsLastSecond()
    {
        using ChordTimeline timeline = Made(6, out _);       // 24 seconds
        timeline.ZoomBy(5, 0);
        timeline.Wheel(-120 * 4, zoom: false, anchorX: 0);
        Assert.True(timeline.Geometry.ViewSeconds < 24);

        Assert.True(timeline.ZoomKey(Keys.Control | Keys.D0));

        Assert.Equal(0, timeline.Geometry.OffsetSeconds);
        Assert.Equal(24, timeline.Geometry.ViewSeconds, 3);
        Assert.True(timeline.ZoomKey(Keys.Control | Keys.NumPad0));
        Assert.Equal(24, timeline.Geometry.ViewSeconds, 3);
    }

    [Fact]
    public void CtrlZero_OnALongSong_ZoomsOutAsFarAsTheTimelineGoes_AndShowsItsStart()
    {
        using ChordTimeline timeline = Made(900, out _);       // an hour
        timeline.Wheel(-120 * 4, zoom: false, anchorX: 0);

        timeline.ZoomKey(Keys.Control | Keys.D0);

        Assert.Equal(TimelineGeometry.MinimumPixelsPerSecond, timeline.Geometry.PixelsPerSecond);
        Assert.Equal(0, timeline.Geometry.OffsetSeconds);
    }

    [Fact]
    public void TheOutlinesBox_IsAStrokeInTheTextColour_RoundThePartInView_WithATintInsideAndNothingElsewhere()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false);
        using var wave = new WaveformStrip { Width = 400, Palette = palette };
        wave.Height = wave.LogicalToDeviceUnits(80);
        wave.Set(null, [], 100);
        wave.SetView(25, 50);
        using var bitmap = new Bitmap(wave.Width, wave.Height);

        wave.DrawToBitmap(bitmap, new Rectangle(0, 0, wave.Width, wave.Height));

        Color frame = palette.Text;
        int bottom = wave.GetPreferredSize(Size.Empty).Height - 1;
        AssertColour(frame, bitmap.GetPixel(150, 0));        // along the top
        AssertColour(frame, bitmap.GetPixel(150, bottom));   // along the foot of the key band
        AssertColour(frame, bitmap.GetPixel(100, 30));       // the left edge, at 25 s of 100 on 400 pixels
        AssertColour(frame, bitmap.GetPixel(199, 30));       // and the right edge, at 50 s
        AssertColour(ColourMath.Mix(palette.Surface, palette.Accent, 0.14), bitmap.GetPixel(150, 30));       // the tint inside
        AssertColour(palette.Surface, bitmap.GetPixel(97, 30));       // the hair of surface colour outside the stroke
        AssertColour(palette.Surface, bitmap.GetPixel(50, 30));
        AssertColour(palette.Surface, bitmap.GetPixel(250, 30));
        AssertColour(palette.Surface, bitmap.GetPixel(150, bottom + 2));
    }

    [Fact]
    public void TheOutlinesBox_IsOpaqueInHighContrast_AndHasNoTint()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;
        using var wave = new WaveformStrip { Width = 400, Palette = palette };
        wave.Height = wave.LogicalToDeviceUnits(80);
        wave.Set(null, [], 100);
        wave.SetView(25, 50);
        using var bitmap = new Bitmap(wave.Width, wave.Height);

        wave.DrawToBitmap(bitmap, new Rectangle(0, 0, wave.Width, wave.Height));

        Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(150, 0).ToArgb());
        Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(100, 30).ToArgb());
        Assert.Equal(palette.Surface.ToArgb(), bitmap.GetPixel(150, 30).ToArgb());
    }

    [Fact]
    public void TheOutlineFramesTheWholeSong_WhenTheTimelineShowsAllOfIt_AndHasNoFrame_ForNoSong_OrANewSong()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false);
        using var wave = new WaveformStrip { Width = 400, Palette = palette };
        wave.Height = wave.LogicalToDeviceUnits(80);
        wave.Set(null, [], 100);
        using var bitmap = new Bitmap(wave.Width, wave.Height);

        Assert.Null(wave.Frame);       // the timeline has not said what it shows
        wave.SetView(0, 100);
        Assert.Equal(wave.Width, wave.Frame!.Value.Width);
        wave.DrawToBitmap(bitmap, new Rectangle(0, 0, wave.Width, wave.Height));
        AssertColour(palette.Text, bitmap.GetPixel(150, 0));
        AssertColour(palette.Text, bitmap.GetPixel(0, 30));
        AssertColour(palette.Text, bitmap.GetPixel(wave.Width - 1, 30));

        wave.SetView(25, 50);
        Assert.NotNull(wave.Frame);
        wave.Set(null, [], 100);                              // another song: nothing is in view until the timeline says so
        Assert.Null(wave.Frame);
        wave.SetView(25, 50);
        wave.SetView(0, 0);
        Assert.Null(wave.Frame);
    }

    [Fact]
    public void ANewView_InvalidatesTheOldAndNewBoxesEdges_AndTheTintOnlyOneHas_AndTheSameViewNothing()
    {
        using var wave = new WaveformStrip { Width = 400, Palette = WindowsTheme.Of(dark: false) };
        wave.Height = wave.LogicalToDeviceUnits(80);
        wave.Set(null, [], 100);
        _ = wave.Handle;      // a control with no window has nothing to invalidate
        wave.SetView(25, 50);
        Rectangle first = wave.Frame!.Value;
        var invalid = new List<Rectangle>();
        wave.Invalidated += (_, e) => invalid.Add(e.InvalidRect);

        wave.SetView(25, 50);
        Assert.Empty(invalid);

        wave.SetView(30, 55);
        Rectangle second = wave.Frame!.Value;
        Assert.NotEmpty(invalid);
        Rectangle reach = Rectangle.Inflate(Rectangle.Union(first, second), 8, 8);
        Assert.All(invalid, rectangle => Assert.True(reach.Contains(rectangle), $"{rectangle} is away from both boxes"));
        Assert.DoesNotContain(invalid, rectangle => rectangle.Contains(150, 30));       // inside both frames: nothing there changed
    }

    private static void AssertColour(Color expected, Color actual)
    {
        Assert.True(
            Math.Abs(expected.R - actual.R) <= 2 && Math.Abs(expected.G - actual.G) <= 2 && Math.Abs(expected.B - actual.B) <= 2,
            $"expected {expected}, got {actual}");
    }
}

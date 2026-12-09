// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The words of the chord section of the analysis window: the sentence beside its title, the spelling by key section, the spoken kinds,
/// the tooltip of a block and the foot's name. The window is a real one, never shown on a screen.</summary>
[Collection(WindowsCollection.Name)]
public sealed class ChordWordsTests
{
    private static AnalysisWindow Window() => new(
        new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { }),
        null,
        () => true);

    /// <summary>A song of three chords, Am, F and C, 5 s each, so that the summary and the "now" line are known.</summary>
    private static SongReport ThreeChords(params ChordSegment[] chords) => SnapshotRunner.AnalysisReport() with
    {
        Chords = chords.Length > 0
            ? chords
            :
            [
                new ChordSegment(0, 5, new Chord(9, ChordQuality.Minor)),
                new ChordSegment(5, 10, new Chord(5, ChordQuality.Major)),
                new ChordSegment(10, 15, new Chord(0, ChordQuality.Major)),
            ],
    };

    private static Label ChordsAside(AnalysisWindow window) => Find<Label>(window, "AnalysisModuleChordsAside");

    [Fact]
    public void TheChordsCard_SaysWhatTheSongMostlyPlays_BesideItsTitle_AndTheTimelineHasTheSameSentence()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Label aside = ChordsAside(window);
        Assert.True(aside.Visible);
        Assert.Equal("Mostly Am, F, C, G", aside.Text);
        Assert.Equal(aside.Text, Find<ChordTimeline>(window, "AnalysisChordTimeline").AccessibleDescription);
        Assert.True(aside.Left >= Find<Label>(window, "AnalysisModuleChordsTitle").Right, "the aside is after the title, not over it");
    }

    [Fact]
    public void TheSummary_NamesAtMostFour_TheOnesWithTheMostTimeFirst()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords(
            new ChordSegment(0, 2, new Chord(7, ChordQuality.Major)),
            new ChordSegment(2, 10, new Chord(9, ChordQuality.Minor)),
            new ChordSegment(10, 14, new Chord(5, ChordQuality.Major)),
            new ChordSegment(14, 17, new Chord(0, ChordQuality.Major)),
            new ChordSegment(17, 20, new Chord(2, ChordQuality.Minor)),
            new ChordSegment(20, 29, null),
            new ChordSegment(29, 30, new Chord(9, ChordQuality.Minor))));

        Assert.Equal("Mostly Am, F, C, Dm", ChordsAside(window).Text);       // G has the least time; a stretch with no chord is not one
    }

    [Fact]
    public void ASongWithNoChords_HasNoAside()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(withChords: false));

        Assert.False(ChordsAside(window).Visible);
    }

    [Fact]
    public void WithAPlayhead_TheAsideSaysWhatSoundsNow_AndWhatComesNext_AndGoesBackToTheSummary()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords());
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        Label aside = ChordsAside(window);

        timeline.PlayheadSeconds = 2;
        Assert.Equal("Now Am, then F", aside.Text);
        Assert.Equal(aside.Text, timeline.AccessibleDescription);
        timeline.PlayheadSeconds = 7;
        Assert.Equal("Now F, then C", aside.Text);
        timeline.PlayheadSeconds = 12;
        Assert.Equal("Now C", aside.Text);       // nothing follows the last one
        timeline.PlayheadSeconds = -1;
        Assert.Equal("Mostly Am, F, C", aside.Text);
    }

    [Fact]
    public void ANoChord_IsADashInTheAside()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords(new ChordSegment(0, 5, null), new ChordSegment(5, 10, new Chord(5, ChordQuality.Major))));
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        timeline.PlayheadSeconds = 2;

        Assert.Equal("Now —, then F", ChordsAside(window).Text);
    }

    [Fact]
    public void TheAside_FollowsTheSoundingChord_NeverLaysTheWindowOut_AndNeverMovesItself()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        Label aside = ChordsAside(window);
        int layouts = window.LayoutCount;
        Rectangle bounds = aside.Bounds;
        var seen = new List<string>();

        // Ten steps that cross three chords (each lasts 6.85 s): the text is written once for each chord, not for each step.
        foreach (double at in new[] { 1, 2, 3, 6, 8, 9, 10, 14, 15, 16 })
        {
            timeline.PlayheadSeconds = at;
            if (seen.Count == 0 || seen[^1] != aside.Text)
            {
                seen.Add(aside.Text);
            }
        }

        Assert.Equal(["Now Am, then F", "Now F, then C", "Now C, then G"], seen);
        Assert.Equal(layouts, window.LayoutCount);
        Assert.Equal(bounds, aside.Bounds);
    }

    [Fact]
    public void TheAside_IsInTheLanguageTheAppSpeaks_AndWrittenAgainWhenItChanges()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords());
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        timeline.PlayheadSeconds = 2;

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();
            Assert.Equal("Ahora Am, luego F", ChordsAside(window).Text);
            timeline.PlayheadSeconds = -1;
            Assert.Equal("Sobre todo Am, F, C", ChordsAside(window).Text);
        }

        window.ApplyText();
        Assert.Equal("Mostly Am, F, C", ChordsAside(window).Text);
    }

    [Fact]
    public void TheChordsCard_SaysItIsExperimental_InEachLanguage_AndAgainWhenTheLanguageChanges()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords());
        var title = Find<Label>(window, "AnalysisModuleChordsTitle");
        var note = Find<Label>(window, "AnalysisChordsExperimental");

        Assert.True(note.Visible);
        Assert.Equal("Chords (experimental)", title.Text);
        Assert.Equal("Chords (experimental)", Find<Control>(window, "AnalysisModuleChords").AccessibleName);
        Assert.StartsWith("Experimental:", note.Text, StringComparison.Ordinal);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();
            Assert.Equal("Acordes (experimental)", title.Text);
            Assert.StartsWith("Experimental:", note.Text, StringComparison.Ordinal);
            Assert.Contains("pueden fallar", note.Text, StringComparison.Ordinal);
        }

        window.ApplyText();
        Assert.Equal("Chords (experimental)", title.Text);
    }

    /// <summary>A song that goes from A flat major to E major, with the same black-key chord in each.</summary>
    private static SongReport KeyChange() => SnapshotRunner.AnalysisReport() with
    {
        KeySections = [new KeySection(0, 60, KeyNotation.Parse("A♭ major")), new KeySection(60, 274, KeyNotation.Parse("E major"))],
        Chords =
        [
            new ChordSegment(10, 20, new Chord(8, ChordQuality.Major)),
            new ChordSegment(70, 80, new Chord(8, ChordQuality.Major)),
        ],
    };

    [Fact]
    public void AChord_IsSpelledByTheKeySectionItStartsIn()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(KeyChange());
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        Assert.Equal("A♭", timeline.ChartName(0));
        Assert.Equal("G♯", timeline.ChartName(1));
        Assert.Equal("A flat major, from 0:10 to 0:20", timeline.AccessibilityObject.GetChild(0)!.Name);
        Assert.Equal("G sharp major, from 1:10 to 1:20", timeline.AccessibilityObject.GetChild(1)!.Name);
        Assert.Equal(KeyNotation.Parse("A♭ major"), window.SpellingKeyAt(10));
        Assert.Equal(KeyNotation.Parse("E major"), window.SpellingKeyAt(70));
    }

    [Fact]
    public void WithOneKeySection_TheHeadersKeySpellsTheChords()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        SongReport report = SnapshotRunner.AnalysisReport() with
        {
            Key = new KeyEstimate(KeyNotation.Parse("F minor"), 0.86, 0.94, IsSettled: true, EvidenceSeconds: 15),
            KeySections = [new KeySection(0, 274, KeyNotation.Parse("E minor"))],
            Chords = [new ChordSegment(0, 10, new Chord(1, ChordQuality.Major))],
        };

        window.ShowReport(report);

        Assert.Equal("D♭", Find<ChordTimeline>(window, "AnalysisChordTimeline").ChartName(0));
        Assert.Equal(KeyNotation.Parse("F minor"), window.SpellingKeyAt(5));
    }

    [Fact]
    public void ABlockHasATooltip_WithItsNameAndItsTimesToATenthOfASecond_SetOnlyWhenTheBlockUnderThePointerChanges()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords(
            new ChordSegment(12.3, 16.04, new Chord(9, ChordQuality.Minor)),
            new ChordSegment(16.04, 20, new Chord(5, ChordQuality.Major))));
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        int y = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight + 10);
        var changes = new List<int>();
        timeline.HoveredChanged += (_, _) => changes.Add(timeline.HoveredIndex);

        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(14), y));
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(14.5), y));
        Assert.Equal("Am · 0:12.3 to 0:16.0", window.ChordTipForTest);
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(18), y));
        Assert.Equal("F · 0:16.0 to 0:20.0", window.ChordTipForTest);
        timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(18), 1));       // the ruler: no block
        Assert.Equal(string.Empty, window.ChordTipForTest);

        Assert.Equal([0, 1, -1], changes);
    }

    [Fact]
    public void TheTooltip_IsInTheLanguageTheAppSpeaks()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(ThreeChords());
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            timeline.MouseMoveAt(new Point(timeline.Geometry.XOf(2), timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight + 10)));

            Assert.Equal("Am · de 0:00.0 a 0:05.0", window.ChordTipForTest);
        }
    }

    [Theory]
    [InlineData(12.3, "0:12.3")]
    [InlineData(0, "0:00.0")]
    [InlineData(59.96, "1:00.0")]
    [InlineData(3725.46, "1:02:05.5")]
    [InlineData(-4, "0:00.0")]
    public void ATimeToATenthOfASecond_IsReadAsAClockWithATenth(double seconds, string expected) =>
        Assert.Equal(expected, AnalysisWindow.TimeText(seconds, tenths: true));

    [Fact]
    public void TheFoot_IsCalledPlaybackAndFiles_InBothLanguages()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        Control foot = Find<Control>(window, "AnalysisFoot");

        Assert.Equal("Playback and files", foot.AccessibleName);
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();
            Assert.Equal("Reproducción y archivos", foot.AccessibleName);
        }
    }

    private static T Find<T>(Control root, string name)
        where T : Control =>
        All(root).OfType<T>().Single(control => control.Name == name);

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
}

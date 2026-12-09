// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;

namespace TrayKey.Tray.Tests;

/// <summary>The window a song is analysed in: its four states, every word it says in the language the app speaks now, and the rule that nothing
/// runs while it is hidden or has nothing to do.</summary>
[Collection(WindowsCollection.Name)]
public sealed class AnalysisWindowTests
{
    private static AnalysisBindings Bindings(TraySettings? settings = null, KeyDetectionMode mode = KeyDetectionMode.Full) => new(
        () => settings ?? new TraySettings(), () => mode, () => KeyCertaintyScale.Fused, () => throw new InvalidOperationException("no parts"),
        (_, _) => { });

    private static AnalysisWindow Window(TraySettings? settings = null, SteppedTime? time = null, bool windowsAnimates = true) =>
        new(Bindings(settings), time, () => windowsAnimates);

    [Fact]
    public void Analysing_ShowsTheTileSearching_TheTitle_TheChips_AndCancel()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());

        window.ShowAnalysing(@"C:\music\Strobe.flac");

        Assert.True(window.IsAnalysing);
        Assert.Equal("Strobe.flac - TrayKey", window.Text);
        Assert.Equal(KeyGlyphs.Idle, window.Tile.ShownTextForTest);
        Assert.Equal(TileMotion.Searching, window.Tile.Motion);
        Assert.Equal("Strobe", Find<Label>(window, "AnalysisFile").Text);
        Assert.Equal(5, window.Stages.ChipCount);
        Assert.DoesNotContain(All(window), control => control.Name == "AnalysisBar");
        Assert.True(window.Loading.Visible);
        Assert.True(window.Loading.CancelButton.Visible);
        Assert.False(Find<Control>(window, "AnalysisModules").Visible);
        Assert.False(window.OpenButton.Visible);
    }

    [Fact]
    public void TheChips_FollowTheStagesThatStartAndEnd_AndLeaveOutThoseThatNeverRun()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");

        window.ShowStage(new SongProgress(SongStage.Reading));
        Assert.Equal(ChipState.Working, window.Stages.StateOf(SongStage.Reading));
        window.ShowStage(new SongProgress(SongStage.Reading, Finished: true));
        window.ShowStage(new SongProgress(SongStage.KeyAndTempo));
        window.ShowStage(new SongProgress(SongStage.Notes));
        window.ShowStage(new SongProgress(SongStage.KeyAndTempo, Finished: true));

        Assert.Equal(ChipState.Done, window.Stages.StateOf(SongStage.Reading));
        Assert.Equal(ChipState.Done, window.Stages.StateOf(SongStage.KeyAndTempo));
        Assert.Equal(ChipState.Working, window.Stages.StateOf(SongStage.Notes));
        Assert.Equal(3, window.Stages.ChipCount);      // no beat model and no chord model in this run: those chips are not left waiting for ever
    }

    [Fact]
    public void TheElapsedTimer_RunsOnlyWhileAnalysingOnScreen()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        Assert.False(window.ElapsedTimerRunning);

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        Assert.True(window.ElapsedTimerRunning);
        Assert.StartsWith("Analysing · 0:0", window.Loading.Working.Text, StringComparison.Ordinal);

        window.Hide();
        Assert.False(window.ElapsedTimerRunning);
        window.Show();
        Assert.True(window.ElapsedTimerRunning);

        window.WindowState = FormWindowState.Minimized;
        Assert.False(window.ElapsedTimerRunning);
        window.WindowState = FormWindowState.Normal;
        Assert.True(window.ElapsedTimerRunning);

        window.ShowProblem(AnalysisProblem.Silent);
        Assert.False(window.ElapsedTimerRunning);
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        Assert.False(window.ElapsedTimerRunning);
    }

    [Fact]
    public void TheElapsedTime_IsTheTimeSinceTheAnalysisBegan()
    {
        var time = new SteppedTime();
        using AnalysisWindow window = OffScreen.Shown(Window(time: time));
        window.ShowAnalysing(@"C:\music\Strobe.flac");

        time.Advance(TimeSpan.FromSeconds(75));
        window.ShowElapsed();

        Assert.Equal("Analysing · 1:15", window.Loading.Working.Text);
    }

    [Fact]
    public void TheTile_StandsInFrontOfTheHeader_WhenTheResultShows()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        Control header = Find<Control>(window, "AnalysisHeader");

        // The tile is the window's own child, over the header's area. The control added first is in front: a header in front of it hides it.
        Assert.True(window.Tile.Bounds.IntersectsWith(header.Bounds), "the tile stands over the header");
        Assert.True(
            window.Controls.GetChildIndex(window.Tile) < window.Controls.GetChildIndex(header), "the header is in front of the tile and hides it");
        Assert.Equal(window.LogicalToDeviceUnits(24), window.Tile.Left);
        Assert.True(window.ClientRectangle.Contains(window.Tile.Bounds));
    }

    [Fact]
    public void ALongName_TakesTwoLinesInTheLoadingColumn_AndIsCutAfterThem()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        string name = string.Join(' ', Enumerable.Repeat("Wake Me Up When September Ends", 6)) + ".flac";

        window.ShowAnalysing(@"C:\music\" + name);
        Label title = Find<Label>(window, "AnalysisFile");
        int line = TextRenderer.MeasureText("Ag", title.Font, Size.Empty, TextFormatFlags.NoPadding).Height;

        Assert.True(title.Height >= 2 * line, $"{title.Height} px tall for lines of {line} px");
        Assert.True(title.Height < 3 * line, "the name is cut after two lines");
        using var picture = new Bitmap(title.Width, title.Height);
        title.DrawToBitmap(picture, new Rectangle(Point.Empty, title.Size));
        bool InkIn(int top, int bottom) => Enumerable.Range(top, bottom - top).Any(y => Enumerable.Range(0, picture.Width)
            .Any(x => picture.GetPixel(x, y).ToArgb() != title.BackColor.ToArgb()));

        Assert.True(InkIn(0, line), "the first line is drawn");
        Assert.True(InkIn(line + 2, (2 * line) - 2), "the second line is drawn: the name wraps instead of being cut after one line");
    }

    [Fact]
    public void TheTileGlows_WhenTheKeyArrives_OnlyWithMotion()
    {
        var time = new SteppedTime();
        using AnalysisWindow moving = OffScreen.Shown(Window(time: time));
        moving.ShowAnalysing(@"C:\music\Strobe.flac");
        moving.ShowReport(SnapshotRunner.AnalysisReport());
        time.Advance(TimeSpan.FromMilliseconds(16));
        moving.Clock.TickForTest();

        Assert.True(moving.Tile.GlowForTest > 0, "the key arrived and the tile did not glow");
        Assert.Equal(TileMotion.Still, moving.Tile.Motion);

        using AnalysisWindow still = OffScreen.Shown(Window(new TraySettings { AnimatePanel = false }, new SteppedTime()));
        still.ShowAnalysing(@"C:\music\Strobe.flac");
        still.ShowReport(SnapshotRunner.AnalysisReport());

        Assert.Equal(0, still.Tile.GlowForTest);
        Assert.False(still.Clock.IsRunning);
    }

    [Fact]
    public void Done_ShowsTheKeyTheBpmHowSureAndWhereTheKeyChanges()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Assert.False(window.IsAnalysing);
        Assert.False(window.Loading.Visible);
        Assert.Equal("A minor", Find<KeyNameLabel>(window, "KeyName").Text);
        Assert.Equal("128 BPM", Find<Label>(window, "AnalysisTempo").Text);
        Assert.Equal("4:34", Find<Label>(window, "AnalysisLength").Text);
        Assert.Equal("Length 4:34", Find<Label>(window, "AnalysisLength").AccessibleName);
        Assert.Equal("A minor, then C♯ minor from 2:41", Find<Label>(window, "AnalysisModuleSongAside").Text);
        Assert.NotEmpty(Find<Label>(window, "AnalysisCertainty").Text);
        Assert.True(window.OpenButton.Visible);
    }

    [Fact]
    public void WithoutTheChordModel_ALineSaysSo_InPlaceOfTheChords()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(withChords: false));

        Assert.Equal(
            "Chords need the chord model, which this copy does not have. Reinstall TrayKey or extract its ZIP again; "
            + "in a clone of the code, run models\\fetch-models.ps1.",
            Find<Label>(window, "AnalysisChordsMessage").Text);
        Assert.False(Find<ChordTimeline>(window, "AnalysisChordTimeline").Visible);
    }

    [Fact]
    public void AKeyThatNeverChanges_HasNoLineAboutIt()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        SongReport steady = SnapshotRunner.AnalysisReport() with { KeySections = [new KeySection(0, 274, KeyNotation.Parse("A minor"))] };

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(steady);

        Assert.False(Find<Label>(window, "AnalysisModuleSongAside").Visible);
    }

    [Theory]
    [InlineData("Unreadable", "This file cannot be read")]
    [InlineData("TooLong", "longer than 30 minutes")]
    [InlineData("Silent", "silent")]
    [InlineData("Stopped", "stopped")]
    [InlineData("Failed", "The analysis failed")]
    public void AProblem_IsAPlainMessage_WithAWayToOpenAnotherFile_AndNoResults(string problemName, string saying)
    {
        using AnalysisWindow window = OffScreen.Shown(Window());

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowProblem(Enum.Parse<AnalysisProblem>(problemName));

        Label message = Find<Label>(window, "AnalysisMessage");
        Assert.True(message.Visible);
        Assert.Contains(saying, message.Text, StringComparison.Ordinal);
        Assert.True(window.Loading.OpenButton.Visible);
        Assert.False(window.Loading.CancelButton.Visible);
        Assert.False(window.OpenButton.Visible);        // the foot is for a song that was found
        Assert.False(Find<Control>(window, "AnalysisModules").Visible);
        Assert.Equal(TileMotion.Still, window.Tile.Motion);
    }

    [Fact]
    public void OpenAnotherAndCancel_AreTheWindowsToAsk_NotItsToAnswer()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        int opened = 0, cancelled = 0;
        window.OpenAnotherRequested += (_, _) => opened++;
        window.CancelRequested += (_, _) => cancelled++;

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.Loading.CancelButton.PerformClick();
        window.ShowReport(SnapshotRunner.AnalysisReport());
        window.OpenButton.PerformClick();
        window.ShowProblem(AnalysisProblem.Stopped);
        window.Loading.OpenButton.PerformClick();

        Assert.Equal((2, 1), (opened, cancelled));
    }

    [Fact]
    public void ChangedToSpanish_EveryWordIsSpanish_InEveryState_AndGoingBackIsTheEnglishItWas()
    {
        Action<AnalysisWindow>[] states =
        [
            w =>
            {
                w.ShowAnalysing(@"C:\music\Strobe.flac");
                w.ShowStage(new SongProgress(SongStage.Reading));
                w.ShowStage(new SongProgress(SongStage.Chords, Finished: true));
            },
            w => { w.ShowAnalysing(@"C:\music\Strobe.flac"); w.ShowReport(SnapshotRunner.AnalysisReport()); },
            w => { w.ShowAnalysing(@"C:\music\Strobe.flac"); w.ShowReport(SnapshotRunner.AnalysisReport(withChords: false)); },
            w => { w.ShowAnalysing(@"C:\music\Strobe.flac"); w.ShowProblem(AnalysisProblem.TooLong); },
        ];

        foreach (Action<AnalysisWindow> state in states)
        {
            using AnalysisWindow window = OffScreen.Shown(Window());
            state(window);
            (string, string)[] english = [.. TextWalk.Of(window)];

            using (LanguageScope.Use(UiLanguage.Spanish))
            {
                window.ApplyText();

                (string Where, string Text)[] spanish = [.. TextWalk.Of(window)];
                Assert.Equal(english.Length, spanish.Length);
                for (int i = 0; i < english.Length; i++)
                {
                    // The file's name, the app's name, what is a key or a number as the app writes it, and "Tempo" are the same in both languages.
                    string text = english[i].Item2;
                    bool same = text.Contains("Strobe", StringComparison.Ordinal) || text.Contains("TrayKey", StringComparison.Ordinal)
                        || text is "128 BPM" or "A minor" or "Am" or "Tempo" || text.StartsWith("Key code", StringComparison.Ordinal);
                    if (text == spanish[i].Text && !same && Regex.IsMatch(text, "[A-Za-z]{4,}"))
                    {
                        Assert.Fail($"{english[i].Item1}: '{text}' stayed in English");
                    }
                }

                Assert.Equal("Strobe.flac - TrayKey", window.Text);
            }

            using (LanguageScope.Use(UiLanguage.English))
            {
                window.ApplyText();

                Assert.Equal(english, TextWalk.Of(window).ToArray());
            }
        }
    }

    [Fact]
    public void InThePseudoLocale_NoWordIsLeftInPlainEnglish_InEveryState()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        using (LanguageScope.Use(UiLanguage.Pseudo))
        {
            window.ApplyText();
            foreach (Action state in new Action[]
            {
                () => { window.ShowAnalysing(@"C:\music\---.flac"); window.ShowStage(new SongProgress(SongStage.Reading)); },
                () => window.ShowReport(SnapshotRunner.AnalysisReport()),
                () => window.ShowReport(SnapshotRunner.AnalysisReport(withChords: false)),
                () => { window.ShowAnalysing(@"C:\music\---.flac"); window.ShowProblem(AnalysisProblem.Silent); },
            })
            {
                state();

                // The file's own name (and the title it is in) is the person's, not the app's.
                PlainEnglish.NoneLeft(
                    TextWalk.Of(window).Where(text => !text.Text.Contains("flac", StringComparison.Ordinal)), "the analysis window");
            }
        }
    }

    [Fact]
    public void AHiddenWindow_RunsNothing_AndAWindowWithNothingToDoRunsNothingEither()
    {
        var time = new SteppedTime();
        using var window = Window(time: time);

        window.ShowAnalysing(@"C:\music\Strobe.flac");

        Assert.False(window.Tile.Animate);          // not on screen
        Assert.False(window.Clock.IsRunning);
        Assert.False(window.Clock.HasThreadForTest);
        Assert.False(window.ElapsedTimerRunning);

        window.Show();
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        Assert.True(window.Tile.Animate);           // working, on screen, motion allowed
        Assert.True(window.Clock.IsRunning);

        window.ShowReport(SnapshotRunner.AnalysisReport());
        for (int frame = 0; frame < 400 && window.Clock.IsRunning; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(16));
            window.Clock.TickForTest();
        }

        Assert.False(window.Clock.IsRunning);       // the glow ended and nothing else moves
        window.Hide();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TheTileSearchesOnlyWhenBothThePersonAndWindowsAllowMotion(bool animateSetting, bool windowsAnimates)
    {
        using var window = Window(new TraySettings { AnimatePanel = animateSetting }, new SteppedTime(), windowsAnimates);
        window.Show();

        window.ShowAnalysing(@"C:\music\Strobe.flac");

        Assert.False(window.Tile.Animate);
        Assert.False(window.Clock.IsRunning);
        window.Hide();
    }

    [Fact]
    public void TheWindow_OpensAtItsSize_NoSmallerThanItsMinimum_AndWithinTheScreen()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;

        Assert.True(window.Width <= area.Width && window.Height <= area.Height);
        Assert.True(window.MinimumSize.Width >= window.LogicalToDeviceUnits(AnalysisWindow.MinimumLogicalWidth));
        Assert.Equal(FormBorderStyle.Sizable, window.FormBorderStyle);
    }

    [Fact]
    public void FocusRestsOnAControlThatDoesNothing_SoSpaceNeverPressesAButtonByItself()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Control first = window.Controls.Cast<Control>().Single(control => control is RestingFocus);

        Assert.True(first.TabStop);
        Assert.Equal(0, first.TabIndex);
    }

    [Fact]
    public void TheTimesThatAreShown_AreMinutesAndSeconds_AndHoursFromAnHour()
    {
        Assert.Equal("0:00", AnalysisWindow.TimeText(0));
        Assert.Equal("4:34", AnalysisWindow.TimeText(274));
        Assert.Equal("1:02:03", AnalysisWindow.TimeText(3723));
    }

    /// <summary>A control that keeps fonts of its own, as the notes view does, and says what it was told.</summary>
    private sealed class FontKeeper : Control, IOwnsDpiFonts
    {
        public List<float> Factors { get; } = [];

        public void ScaleFonts(float factor) => Factors.Add(factor);
    }

    [Fact]
    public void FollowDpi_ScalesTheKeyNameAndTheNotes_AndMakesTheMinimumSizeAgain()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        var keeper = new FontKeeper();
        Find<Control>(window, "AnalysisModules").Controls.Add(keeper);
        KeyNameLabel key = Find<KeyNameLabel>(window, "KeyName");
        float em = DpiFonts.EmPixels(key.Font);
        window.MinimumSize = new Size(1, 1);        // what a window that WinForms did not scale would still hold from the DPI it came from

        window.FollowDpi(2f);

        Assert.Equal([2f], keeper.Factors);
        Assert.Equal(em * 2, DpiFonts.EmPixels(key.Font), 1);
        Assert.True(window.MinimumSize.Width >= window.LogicalToDeviceUnits(AnalysisWindow.MinimumLogicalWidth));
        Assert.True(window.MinimumSize.Height >= window.LogicalToDeviceUnits(AnalysisWindow.MinimumLogicalHeight));
    }

    [Fact]
    public void ADropOfOneSupportedFile_IsCopied_AndAnythingElseIsNot()
    {
        string folder = Path.Combine(Path.GetTempPath(), "kft-drop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string song = Path.Combine(folder, "Strobe.wav"), notes = Path.Combine(folder, "notes.txt");
            File.WriteAllBytes(song, [0]);
            File.WriteAllBytes(notes, [0]);

            Assert.Equal(DragDropEffects.Copy, AnalysisWindow.DropEffectFor(new DataObject(DataFormats.FileDrop, new[] { song })));
            Assert.Equal(DragDropEffects.None, AnalysisWindow.DropEffectFor(new DataObject(DataFormats.FileDrop, new[] { notes })));
            Assert.Equal(DragDropEffects.None, AnalysisWindow.DropEffectFor(new DataObject(DataFormats.FileDrop, new[] { song, song })));
            Assert.Equal(DragDropEffects.None, AnalysisWindow.DropEffectFor(new DataObject(DataFormats.Text, song)));
            Assert.Equal(DragDropEffects.None, AnalysisWindow.DropEffectFor(null));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ADroppedSong_IsHandedToTheHost_ByTheWindow()
    {
        string path = Path.Combine(Path.GetTempPath(), "kft-drop-" + Guid.NewGuid().ToString("N") + ".wav");
        File.WriteAllBytes(path, [0]);
        try
        {
            using AnalysisWindow window = Window();
            var dropped = new List<string>();
            window.FileDropped += (_, file) => dropped.Add(file);

            window.DropFiles(new DataObject(DataFormats.FileDrop, new[] { path }));
            window.DropFiles(new DataObject(DataFormats.Text, path));

            Assert.Equal([path], dropped);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OnTheAppsOwnKindOfThread_TheWindowAcceptsDrops_AndAnyOtherThreadCanStillMakeIt()
    {
        bool? accepts = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using AnalysisWindow window = Window();
                _ = window.Handle;
                accepts = window.AllowDrop;
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.True(accepts);
        using AnalysisWindow other = Window();       // this thread is not an STA: no registration, and no exception
        _ = other.Handle;
        Assert.False(other.AllowDrop);
    }

    private static readonly string[] LeftAlignedNames = ["AnalysisFile", "KeyTile", "AnalysisModuleSong", "AnalysisModuleChords", "TransportBack"];

    [Fact]
    public void TheTitle_TheHeader_TheModules_AndTheFoot_ShareOneLeftEdge()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        int[] edges =
        [
            .. LeftAlignedNames
                .Select(name => Find<Control>(window, name))
                .Select(control => window.PointToClient(control.Parent!.PointToScreen(control.Location)).X),
        ];

        Assert.True(edges.Distinct().Count() == 1, string.Join(", ", LeftAlignedNames.Zip(edges, (name, edge) => $"{name} {edge}")));
        Assert.Equal(window.LogicalToDeviceUnits(24), edges[0]);
    }

    [Theory]
    [InlineData("Wake Me Up When September Ends.flac", false)]
    [InlineData("Wake Me Up When September Ends.flac", true)]
    [InlineData("Green Day - Wake Me Up When September Ends (Live at Wembley Stadium 2010 remastered, with a very long name indeed).flac", false)]
    public void TheTitle_IsAsTallAsItsText_InEveryState(string file, bool spanish)
    {
        using (LanguageScope.Use(spanish ? UiLanguage.Spanish : UiLanguage.English))
        {
            using AnalysisWindow window = OffScreen.Shown(Window());
            window.ApplyText();
            Action<AnalysisWindow>[] states =
            [
                w => w.ShowAnalysing(@"C:\music\" + file),
                w => { w.ShowAnalysing(@"C:\music\" + file); w.ShowReport(SnapshotRunner.AnalysisReport()); },
                w => { w.ShowAnalysing(@"C:\music\" + file); w.ShowProblem(AnalysisProblem.Silent); },
            ];

            foreach (Action<AnalysisWindow> state in states)
            {
                state(window);
                AssertTitleIsWhole(window);
                window.FollowDpi(1.5f);
                AssertTitleIsWhole(window);
                window.FollowDpi(2f / 1.5f);
                AssertTitleIsWhole(window);
            }
        }
    }

    private static void AssertTitleIsWhole(AnalysisWindow window)
    {
        Label title = Find<Label>(window, "AnalysisFile");
        int needed = TextRenderer.MeasureText(title.Text, title.Font).Height;
        Assert.True(title.Height >= needed, $"the title row is {title.Height} px tall and its text needs {needed}");
    }

    [Theory]
    [InlineData(1100, 720)]
    [InlineData(760, 560)]
    public void TheSaveAndOpenButtons_AreInTheFoot_NotInTheScrolledArea(int logicalWidth, int logicalHeight)
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ClientSize = new Size(window.LogicalToDeviceUnits(logicalWidth), window.LogicalToDeviceUnits(logicalHeight));
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Control[] controls = [window.OpenButton, .. window.Transport.Controls.Cast<Control>()];
        foreach (Control control in controls)
        {
            Rectangle inWindow = window.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
            Assert.True(window.ClientRectangle.Contains(inWindow), $"{control.Name} is at {inWindow} in a client of {window.ClientRectangle}");
            for (Control? up = control.Parent; up is not null; up = up.Parent)
            {
                Assert.NotEqual("AnalysisScroller", up.Name);
            }
        }
    }

    [Fact]
    public void ThereIsNoCopyButton()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Assert.DoesNotContain(All(window), control => control.Name == "AnalysisCopy");
        var resources = new System.Resources.ResourceManager("TrayKey.Tray.Resources.Strings", typeof(AnalysisWindow).Assembly);
        Assert.Null(resources.GetString("Analysis_Copy", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TheNotes_HaveThePanelsBarWidth()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        window.Notes.RedrawForTest();

        using var host = new Form();
        using var clock = new FrameClock(host, new SteppedTime());
        using var panelsNotes = new NotesView(clock)
        {
            Size = new Size(window.LogicalToDeviceUnits(328), window.LogicalToDeviceUnits(104)),
        };
        host.Controls.Add(panelsNotes);
        OffScreen.Shown(host);
        panelsNotes.RedrawForTest();

        Assert.Equal(panelsNotes.BarBoundsForTest(0).Width, window.Notes.BarBoundsForTest(0).Width);
    }

    [Fact]
    public void EveryHeaderView_IsPaintedOnTheWindowsBase()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());
        ThemePalette palette = WindowsTheme.Palette;

        Assert.Equal(palette.Base, window.Tile.Palette.Surface);
        Assert.Equal(palette.Base, window.Notes.Palette.Surface);
        Assert.Equal(palette.Base, window.BackColor);
    }

    [Fact]
    public void TheResults_AreThreeModules_SongChordsTempo_WithSubtitleTitles()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        string[] names = ["AnalysisModuleSong", "AnalysisModuleChords", "AnalysisModuleTempo"];
        string[] titles = ["Song", "Chords (experimental)", "Tempo"];
        Card[] cards = [.. names.Select(name => Find<Card>(window, name))];
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(titles[i], cards[i].AccessibleName);
            Label title = Find<Label>(window, names[i] + "Title");
            Assert.Equal(titles[i], title.Text);
            Assert.Equal(Typeface.Subtitle, title.Font.SizeInPoints);
            int needed = TextRenderer.MeasureText(title.Text, title.Font).Width;
            Assert.True(title.Width >= needed, $"'{title.Text}' needs {needed} px and its label is {title.Width} wide");
            Assert.True(i == 0 || cards[i].Top > cards[i - 1].Bottom, "the modules are one under another, in order");
        }
    }

    [Fact]
    public void ThereIsNoChordList()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Assert.DoesNotContain(All(window), control => control is ListBox);
        Assert.Null(typeof(AnalysisWindow).Assembly.GetType("TrayKey.Tray.Analysis.ChordList"));
        Assert.Null(typeof(AnalysisWindow).Assembly.GetType("TrayKey.Tray.Analysis.ChordRow"));
    }

    [Fact]
    public void ASingleKeySection_TakesTheHeadersKey()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        SongReport report = SnapshotRunner.AnalysisReport() with { KeySections = [new KeySection(0, 274, KeyNotation.Parse("C minor"))] };

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(report);

        KeySection band = Assert.Single(window.Wave.Sections);
        Assert.Equal(report.Key!.Key, band.Key);
        Assert.Equal(report.DurationSeconds, band.EndSeconds);
    }

    [Fact]
    public void TwoOrMoreKeySections_AreShownAsTheyAre()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        SongReport report = SnapshotRunner.AnalysisReport();

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(report);

        Assert.Equal(report.KeySections, window.Wave.Sections);
    }

    [Fact]
    public void TheOutlineFramesWhatTheTimelineShows_AndFollowsEveryScrollAndZoomWithoutALayout()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(duration: 1200));
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        int layouts = window.LayoutCount;

        Rectangle first = window.Wave.Frame!.Value;
        Assert.Equal(0, first.X);
        Assert.Equal(window.Wave.Width * timeline.Geometry.ViewSeconds / 1200, first.Width, 2.0);

        timeline.Wheel(-120 * 8, zoom: false, anchorX: 0);
        Rectangle scrolled = window.Wave.Frame!.Value;
        Assert.Equal(window.Wave.Width * timeline.Geometry.OffsetSeconds / 1200, scrolled.X, 2.0);
        Assert.InRange(scrolled.Width, first.Width - 1, first.Width + 1);

        timeline.ZoomKey(Keys.Control | Keys.OemMinus);
        Assert.True(window.Wave.Frame!.Value.Width > scrolled.Width);

        timeline.ZoomKey(Keys.Control | Keys.D0);
        Assert.Equal(0, window.Wave.Frame!.Value.X);

        Assert.Equal(layouts, window.LayoutCount);
    }

    [Fact]
    public void TheOutlineFramesAllOfASongTheTimelineShowsWhole_AndHasNoFrame_ForOneWithNoChords()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(duration: 1200));
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        Assert.NotNull(window.Wave.Frame);

        window.ShowReport(SnapshotRunner.AnalysisReport(duration: 5));       // the view is longer than the song
        Assert.Equal(window.Wave.Width, window.Wave.Frame!.Value.Width);       // all of it: the box fills the strip and stays in view

        window.ShowReport(SnapshotRunner.AnalysisReport(duration: 1200));
        Assert.NotNull(window.Wave.Frame);
        timeline.ZoomKey(Keys.Control | Keys.D0);
        Assert.NotNull(window.Wave.Frame);       // 1200 s do not fit: the timeline shows as much as it can, and the frame says how much

        window.ShowReport(SnapshotRunner.AnalysisReport(duration: 1200, withChords: false));
        Assert.Null(window.Wave.Frame);       // there is no timeline to frame
    }

    [Fact]
    public void TheChordsHint_SaysThatCtrlWithPlusOrMinusZooms()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        Assert.EndsWith("; Ctrl with + or − zooms", Find<Label>(window, "AnalysisChordsHint").Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheThreeModules_FitTheWindowAtItsDefaultSize_WithoutScrolling()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        window.ClientSize = new Size(
            window.LogicalToDeviceUnits(AnalysisWindow.LogicalWidth), window.LogicalToDeviceUnits(AnalysisWindow.LogicalHeight));
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport());

        ScrollViewport scroller = Find<ScrollViewport>(window, "AnalysisScroller");

        Assert.False(scroller.Scrolls, $"the modules are {scroller.ContentHeight} px tall in a viewport of {scroller.ClientSize.Height}");
    }

    [Fact]
    public void AModuleWithNothingToShow_IsLeftOut()
    {
        using AnalysisWindow window = OffScreen.Shown(Window());
        SongReport quiet = SnapshotRunner.AnalysisReport() with { Waveform = new Waveform([], []), TempoCurve = [], Tempo = null };

        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(quiet);

        Assert.False(Find<Card>(window, "AnalysisModuleSong").Visible);
        Assert.True(Find<Card>(window, "AnalysisModuleTempo").Visible);       // it says there was no steady beat
        Assert.Equal("No steady beat was found", Find<Label>(window, "AnalysisTempoMessage").Text);
        Assert.False(Find<TempoLane>(window, "AnalysisTempoLane").Visible);
        Assert.True(Find<Card>(window, "AnalysisModuleChords").Visible);
    }

    private static T Find<T>(Control root, string name)
        where T : Control =>
        All(root).OfType<T>().Single(control => control.Name == name);

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>The analysis window's keyboard: Space, K, the arrows, J, L, Home, End, Ctrl+O, decided from the control the key is
/// addressed to, and the focus handed back after a click so that Space never presses the button last clicked.</summary>
[Collection(WindowsCollection.Name)]
public sealed partial class KeyboardTests
{
    private const int WmKeyDown = 0x0100;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private static AnalysisWindow Done(FakeFilePlayback fake, string file = @"C:\music\Strobe.flac")
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { })
        {
            NewPlayer = () => fake,
        };
        AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, new SteppedTime(), () => true));
        window.ShowAnalysing(file);
        window.ShowReport(SnapshotRunner.AnalysisReport(beats: true));
        Application.DoEvents();       // the window's Shown event is posted: let it put the focus where it rests before a test moves it
        return window;
    }

    private static T Find<T>(Control root, string name) where T : Control => (T)root.Controls.Find(name, searchAllChildren: true).Single();

    private static RestingFocus Resting(AnalysisWindow window) => window.Controls.OfType<RestingFocus>().Single();

    /// <summary>A key going down to <paramref name="target"/> as the message loop sends it: true if the window (or a parent) took it.</summary>
    private static bool Press(Control target, Keys key)
    {
        Message message = Message.Create(target.Handle, WmKeyDown, (IntPtr)(int)key, IntPtr.Zero);
        return target.PreProcessMessage(ref message);
    }

    [Fact]
    public void Space_OnTheRestingFocus_PlaysThenPauses()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Assert.True(Press(Resting(window), Keys.Space));
        Assert.True(fake.IsPlaying);
        Assert.True(Press(Resting(window), Keys.Space));
        Assert.False(fake.IsPlaying);
    }

    [Fact]
    public void HoldingSpace_PlaysOnce_NotOnEveryRepeat()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Assert.True(window.ProcessKey(Resting(window), Keys.Space));
        Assert.True(window.ProcessKey(Resting(window), Keys.Space, repeat: true));
        Assert.True(window.ProcessKey(Resting(window), Keys.K, repeat: true));
        Assert.True(fake.IsPlaying);
    }

    [Fact]
    public void Space_OnAButton_IsTheButtons()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Assert.False(Press(window.OpenButton, Keys.Space));
        Assert.False(Press(window.Transport.PlayPauseButton, Keys.Space));
        Assert.False(fake.IsPlaying);
    }

    [Fact]
    public void Space_OnTheChoiceBox_IsTheBoxs()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Assert.False(Press(window.BeatsBox, Keys.Space));
        Assert.False(fake.IsPlaying);
    }

    [Fact]
    public void Space_OnTheTimeline_Plays()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Assert.True(Press(Find<ChordTimeline>(window, "AnalysisChordTimeline"), Keys.Space));
        Assert.True(fake.IsPlaying);
    }

    [Fact]
    public void Arrows_OnTheTimeline_MoveTheChord_ElsewhereSeekFiveSeconds()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        Assert.False(Press(timeline, Keys.Right));        // the timeline's own: the window leaves it alone
        Assert.False(Press(timeline, Keys.Left));
        Assert.False(Press(window.BeatsBox, Keys.Right));
        Assert.Equal(0, fake.Position);

        Assert.True(Press(Resting(window), Keys.Right));
        Assert.True(Press(window.OpenButton, Keys.Right));
        Assert.Equal(10, fake.Position);
        Assert.True(Press(Resting(window), Keys.Left));
        Assert.Equal(5, fake.Position);
    }

    [Fact]
    public void JKL_Work_EverywhereButATextBox()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        var box = new TextBox();
        window.Controls.Add(box);
        _ = box.Handle;

        Assert.True(Press(timeline, Keys.L));
        Assert.True(Press(window.OpenButton, Keys.L));
        Assert.True(Press(window.BeatsBox, Keys.L));
        Assert.True(Press(Resting(window), Keys.J));
        Assert.Equal(10, fake.Position);

        Assert.True(Press(timeline, Keys.K));
        Assert.True(fake.IsPlaying);
        Assert.True(Press(window.OpenButton, Keys.K));
        Assert.False(fake.IsPlaying);

        Assert.False(Press(box, Keys.K));
        Assert.False(Press(box, Keys.J));
        Assert.False(Press(box, Keys.L));
        Assert.False(fake.IsPlaying);
        Assert.Equal(10, fake.Position);
    }

    [Fact]
    public void ShiftEnter_IsTheTimelinesToAnswer_NotTheWindows()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");
        double start = SnapshotRunner.AnalysisReport(beats: true).Chords![3].StartSeconds;

        Assert.False(window.ProcessKey(timeline, Keys.Shift | Keys.Enter));       // a combination is not the window's: it goes on to the timeline
        Assert.False(fake.IsPlaying);

        timeline.SelectedIndex = 3;
        Assert.True(timeline.Press(Keys.Enter, shift: true));

        Assert.True(fake.IsPlaying);
        Assert.Equal(start, fake.Position);
    }

    [Fact]
    public void HomeEnd_SeekOutsideTheTimeline_SelectInsideIt()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        Assert.True(Press(Resting(window), Keys.End));
        Assert.Equal(274, fake.Position);
        Assert.True(Press(window.OpenButton, Keys.Home));
        Assert.Equal(0, fake.Position);

        window.TogglePlayback();
        Assert.True(Press(Resting(window), Keys.End));
        Assert.False(fake.IsPlaying);      // playback stops at the end

        // The timeline's own, in a window small enough for the modules to scroll, where the scroll viewport would take Home and End.
        window.ClientSize = new Size(
            window.LogicalToDeviceUnits(AnalysisWindow.MinimumLogicalWidth), window.LogicalToDeviceUnits(AnalysisWindow.MinimumLogicalHeight));
        Assert.True(Find<ScrollViewport>(window, "AnalysisScroller").Scrolls);
        window.ActiveControl = timeline;
        fake.Seek(100);
        Assert.False(Press(timeline, Keys.Home));
        Assert.False(Press(timeline, Keys.End));
        Assert.Equal(100, fake.Position);
        Assert.True(timeline.Press(Keys.End));
        Assert.Equal(39, timeline.SelectedIndex);
    }

    [Fact]
    public void CtrlWithPlusMinusOrZero_IsLeftToTheTimeline_AndThePlayerIsNotTouched()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        var timeline = Find<ChordTimeline>(window, "AnalysisChordTimeline");

        foreach (Keys key in new[] { Keys.Oemplus, Keys.Add, Keys.OemMinus, Keys.Subtract, Keys.D0, Keys.NumPad0 })
        {
            Assert.False(window.ProcessKey(timeline, Keys.Control | key));      // a combination is not the window's: it goes on to the timeline
            Assert.False(window.ProcessKey(Resting(window), Keys.Control | key));
        }

        Assert.False(fake.IsPlaying);
        Assert.Equal(0, fake.Position);
        double before = timeline.Geometry.PixelsPerSecond;
        Assert.True(timeline.ZoomKey(Keys.Control | Keys.Oemplus));
        Assert.True(timeline.Geometry.PixelsPerSecond > before);
    }

    [Fact]
    public void CtrlO_AsksForAnotherFile()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback { Duration = 274 });
        int opened = 0;
        window.OpenAnotherRequested += (_, _) => opened++;

        Assert.True(window.ProcessKey(Resting(window), Keys.Control | Keys.O));
        Assert.Equal(1, opened);
    }

    [Fact]
    public void NoKeyActs_WhileAnalysing()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);
        int opened = 0;
        window.OpenAnotherRequested += (_, _) => opened++;

        window.ShowAnalysing(@"C:\music\Other.flac");
        Assert.False(window.ProcessKey(Resting(window), Keys.Space));
        Assert.False(window.ProcessKey(Resting(window), Keys.Right));
        Assert.False(fake.IsPlaying);
        Assert.True(window.ProcessKey(Resting(window), Keys.Control | Keys.O));       // another file can always be asked for
        Assert.Equal(1, opened);

        window.ShowProblem(AnalysisProblem.Unreadable);
        Assert.False(window.ProcessKey(Resting(window), Keys.Space));
        Assert.True(window.ProcessKey(Resting(window), Keys.Control | Keys.O));
        Assert.Equal(2, opened);
    }

    [Fact]
    public void TheMediaKey_PlaysAndPauses()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Assert.True(Press(window.OpenButton, Keys.MediaPlayPause));
        Assert.True(fake.IsPlaying);
        Assert.True(Press(Resting(window), Keys.MediaPlayPause));
        Assert.False(fake.IsPlaying);
    }

    [Fact]
    public void AClickOnATransportButton_GivesTheFocusBackToTheRestingFocus()
    {
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(fake);

        Control[] buttons = [window.Transport.PlayPauseButton, window.Transport.BackButton, window.Transport.ForwardButton, window.OpenButton];
        foreach (Control button in buttons)
        {
            window.ActiveControl = button;
            _ = SendMessage(button.Handle, WmLButtonDown, (IntPtr)1, (IntPtr)((5 << 16) | 5));
            _ = SendMessage(button.Handle, WmLButtonUp, IntPtr.Zero, (IntPtr)((5 << 16) | 5));
            Application.DoEvents();

            Assert.Same(Resting(window), window.ActiveControl);
        }
    }

    [Fact]
    public void AButtonPressedFromTheKeyboard_KeepsTheFocus()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback { Duration = 274 });
        window.ActiveControl = window.Transport.PlayPauseButton;

        window.Transport.PlayPauseButton.PerformClick();
        Application.DoEvents();

        Assert.Same(window.Transport.PlayPauseButton, window.ActiveControl);
    }

    [Fact]
    public void EveryTransportButton_HasItsTip()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback { Duration = 274 });

        Assert.Equal("Play or pause (Space or K)", window.TipFor(window.Transport.PlayPauseButton));
        Assert.Equal("Back 5 seconds (Left arrow or J)", window.TipFor(window.Transport.BackButton));
        Assert.Equal("Forward 5 seconds (Right arrow or L)", window.TipFor(window.Transport.ForwardButton));
        Assert.Equal("Open another song (Ctrl+O)", window.TipFor(window.OpenButton));
    }

    [Fact]
    public void Tab_VisitsTheControlsInTheOrderOfTheMap()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback { Duration = 274 });
        window.ActiveControl = Resting(window);
        var visited = new List<string>();
        for (int step = 0; step < 14 && window.ActiveControl is { } active; step++)
        {
            visited.Add(active.Name);
            if (!window.SelectNextControl(active, forward: true, tabStopOnly: true, nested: true, wrap: false))
            {
                break;
            }
        }

        Assert.Equal(
            ["RestingFocus", "AnalysisChordTimeline", "AnalysisBeatsPerBar", "TransportBack", "TransportPlay", "TransportForward",
                "TransportMute", "TransportVolume", "AnalysisOpenAnother"],
            visited);
    }

    [Theory]
    [InlineData("Button", Keys.Space, true)]
    [InlineData("Choice", Keys.Space, true)]
    [InlineData("Timeline", Keys.Space, false)]
    [InlineData("Plain", Keys.Space, false)]
    [InlineData("Text", Keys.K, true)]
    [InlineData("Text", Keys.J, true)]
    [InlineData("Text", Keys.L, true)]
    [InlineData("Button", Keys.K, false)]
    [InlineData("Timeline", Keys.Left, true)]
    [InlineData("Timeline", Keys.Home, true)]
    [InlineData("Choice", Keys.Right, true)]
    [InlineData("Choice", Keys.End, true)]
    [InlineData("Button", Keys.Left, false)]
    [InlineData("Plain", Keys.End, false)]
    [InlineData("Timeline", Keys.K, false)]
    public void UsesKey_SaysWhetherTheControlKeepsTheKeyForItself(string kind, Keys key, bool expected)
    {
        using Control target = kind switch
        {
            "Button" => new FluentButton(),
            "Choice" => new ChoiceBox(),
            "Timeline" => new ChordTimeline(),
            "Text" => new TextBox(),
            _ => new RestingFocus(),
        };

        Assert.Equal(expected, AnalysisWindow.UsesKey(target, key));
    }
}

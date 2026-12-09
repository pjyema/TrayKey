// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The microphone's switch in the panel's footer and everything that changes with it: what the toggle says and does, the notices that come
/// with a microphone Windows will not give, and what the panel shows of the music while the room is what is heard.</summary>
[Collection(WindowsCollection.Name)]
public class PanelMicrophoneTests
{
    private static readonly CaptureStatus OnTheMicrophone =
        new(true, "Microphone Array", CaptureProblem.None, "48 kHz stereo", AudioSource.Microphone, "raw");

    private static readonly ListeningReading Idle = new(
        ListeningState.Idle, null, null, null, null, WindowSeconds: 15, LevelDb: -120, TimeSpan.Zero, TimeSpan.Zero, StartedNewSegment: false,
        TimeSpan.FromSeconds(2.5));

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static Rectangle InPanel(InfoPanel panel, Control control) => panel.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));

    [Fact]
    public void TheToggle_SaysWhatItDoes_AndFollowsTheSourceOfTheState()
    {
        using InfoPanel panel = OffScreen.Panel();
        MicrophoneButton toggle = panel.MicrophoneToggle;

        Assert.Equal("Listen through the microphone", toggle.AccessibleName);
        Assert.Equal("Instead of this PC's sound, listen to music playing nearby", toggle.AccessibleDescription);
        Assert.Equal("Instead of this PC's sound, listen to music playing nearby", panel.ToolTipOf(toggle));
        Assert.Equal(AccessibleRole.CheckButton, toggle.AccessibilityObject.Role);
        Assert.True(toggle.TabStop);
        Assert.False(toggle.AccessibilityObject.State.HasFlag(AccessibleStates.Checked));

        panel.ShowState(new PanelState { Capture = OnTheMicrophone, Source = AudioSource.Microphone });

        Assert.True(toggle.Checked);
        Assert.True(toggle.AccessibilityObject.State.HasFlag(AccessibleStates.Checked));
        Assert.Equal("Listen through the microphone", toggle.AccessibleName);      // the name is the same; whether it is on is its state

        panel.ShowState(new PanelState());

        Assert.False(toggle.Checked);
    }

    [Fact]
    public void PressingTheToggle_AsksOnce_AndAStateThatSaysSoDoesNotAsk()
    {
        using InfoPanel panel = OffScreen.Panel();
        var asked = new List<bool>();
        panel.MicrophoneToggled += (_, on) => asked.Add(on);

        panel.MicrophoneToggle.AccessibilityObject.DoDefaultAction();      // what Narrator's toggle, and Space on the focused button, do

        Assert.Equal([true], asked);

        panel.ShowState(new PanelState { Capture = OnTheMicrophone, Source = AudioSource.Microphone });
        panel.ShowState(new PanelState());

        Assert.Equal([true], asked);
    }

    [Fact]
    public void WhileTheAppSwitches_TheToggleCannotBePressed()
    {
        using InfoPanel panel = OffScreen.Panel();

        panel.MicrophoneEnabled = false;
        Assert.False(panel.MicrophoneToggle.Enabled);

        panel.MicrophoneEnabled = true;
        Assert.True(panel.MicrophoneToggle.Enabled);
    }

    [Fact]
    public void TheToggle_SitsInTheFooter_BeforeTheGear_OnTheSameLine_AndNeverMovesAPanelWhenPressed()
    {
        using InfoPanel panel = OffScreen.Panel();
        panel.ShowState(new PanelState { Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None) });

        Rectangle toggle = InPanel(panel, panel.MicrophoneToggle);
        Rectangle gear = InPanel(panel, Descendants(panel).OfType<IconButton>().Single());
        Label status = Descendants(panel).OfType<Label>().Single(label => label.Text.StartsWith("Listening to", StringComparison.Ordinal));

        Assert.True(toggle.Right <= gear.Left, "the toggle is before the gear");
        Assert.InRange(toggle.Top + (toggle.Height / 2), gear.Top + (gear.Height / 2) - 1, gear.Top + (gear.Height / 2) + 1);
        Assert.True(InPanel(panel, status).Right <= toggle.Left, "the status line keeps clear of both buttons");
        Assert.True(toggle.Width >= panel.LogicalToDeviceUnits(32) && toggle.Height >= panel.LogicalToDeviceUnits(32), "a 32 px target at least");
        Assert.False(PanelMove.StartsAMove(panel.MicrophoneToggle));
    }

    [Fact]
    public void OnTheMicrophone_NowPlayingIsHidden_AndTheIdleTitleSaysNothingHeard()
    {
        using InfoPanel panel = OffScreen.Panel();
        var track = new TrackEntry(new NowPlaying("Around the World", "Daft Punk", "Spotify"), null, null);
        PanelState idle = new()
        {
            Capture = OnTheMicrophone,
            Reading = Idle,
            NowPlaying = track,
            Source = AudioSource.Microphone,
        };

        panel.ShowState(idle);
        panel.LayOutPending();

        Assert.DoesNotContain(
            Descendants(panel).OfType<Label>(), label => label.Visible && label.Text.StartsWith("Now playing", StringComparison.Ordinal));
        Assert.Contains(Descendants(panel).OfType<Label>(), label => label.Visible && label.Text == "Nothing heard");

        panel.ShowState(idle with { Source = AudioSource.ThisPc });
        panel.LayOutPending();

        Assert.Contains(Descendants(panel).OfType<Label>(), label => label.Visible && label.Text.StartsWith("Now playing", StringComparison.Ordinal));
        Assert.Contains(Descendants(panel).OfType<Label>(), label => label.Visible && label.Text == "Nothing playing");
    }

    public static TheoryData<string> Notices => ["blocked", "none", "silent"];

    private static PanelNotice NoticeFor(string which, Action open) => which switch
    {
        "blocked" => PanelNotices.MicrophoneBlocked(open),
        "none" => PanelNotices.NoMicrophone(open),
        _ => PanelNotices.MicrophoneSilent(open),
    };

    [Theory]
    [MemberData(nameof(Notices))]
    public void EachMicrophoneNotice_ShowsItsLink_AndTheLinkCallsItsLauncher(string which)
    {
        using InfoPanel panel = OffScreen.Panel();
        int opened = 0;
        PanelNotice notice = NoticeFor(which, () => opened++);

        panel.ShowState(new PanelState { Capture = OnTheMicrophone, Source = AudioSource.Microphone, Notice = notice });
        panel.LayOutPending();

        Assert.True(panel.NoticeLinkLabel.Visible);
        Assert.Equal(notice.Link!.Text, panel.NoticeLinkLabel.Text);
        Assert.NotEmpty(notice.Link.Text);
        Assert.True(panel.NoticeLinkLabel.Height > 0 && panel.NoticeLinkLabel.Bottom <= panel.NoticeLinkLabel.Parent!.ClientSize.Height,
            "the link is inside the notice box");

        panel.PressNoticeLink();

        Assert.Equal(1, opened);
    }

    [Fact]
    public void ANoticeWithALink_IsAsTallAsItsLink_EvenWhenThePanelIsLaidOutBeforeItIsShown()
    {
        using var panel = new InfoPanel();      // not shown: the tray lays a hidden panel out and then shows it
        var state = new PanelState { Source = AudioSource.Microphone, Notice = PanelNotices.MicrophoneBlocked(() => { }) };

        panel.ShowState(state);
        panel.LayOutPending();

        Control box = panel.NoticeLinkLabel.Parent!;
        Assert.True(panel.NoticeLinkLabel.Height > 0, "the link has room");
        Assert.True(box.Height >= panel.NoticeLinkLabel.Height + panel.NoticeLinkLabel.Top, "the box reaches past the link");
    }

    [Fact]
    public void ANoticeWithNoLink_ShowsNone_AndAPressDoesNothing()
    {
        using InfoPanel panel = OffScreen.Panel();

        panel.ShowState(new PanelState { Notice = PanelNotices.ModelMissing });
        panel.LayOutPending();

        Assert.False(panel.NoticeLinkLabel.Visible);
        panel.PressNoticeLink();      // nothing to open, and no failure
    }

    [Theory]
    [InlineData(CaptureProblem.MicrophoneBlocked, true)]
    [InlineData(CaptureProblem.NoMicrophone, true)]
    [InlineData(CaptureProblem.MicrophoneSilent, true)]
    [InlineData(CaptureProblem.MicrophoneUnavailable, false)]
    [InlineData(CaptureProblem.None, false)]
    [InlineData(CaptureProblem.DeviceStopped, false)]
    public void OnlyTheProblemsThatNeedAnExplanationGetANotice(CaptureProblem problem, bool hasNotice)
    {
        PanelNotice? notice = PanelNotices.ForMicrophone(problem, () => { }, () => { });

        Assert.Equal(hasNotice, notice is not null);
    }

    [Fact]
    public void TheBlockedNotice_SendsThePersonToTheMicrophonePrivacyPage_AndTheOthersToTheSoundSettings()
    {
        var opened = new List<string>();

        PanelNotices.ForMicrophone(CaptureProblem.MicrophoneBlocked, () => opened.Add("privacy"), () => opened.Add("sound"))!.Link!.Open();
        PanelNotices.ForMicrophone(CaptureProblem.NoMicrophone, () => opened.Add("privacy"), () => opened.Add("sound"))!.Link!.Open();
        PanelNotices.ForMicrophone(CaptureProblem.MicrophoneSilent, () => opened.Add("privacy"), () => opened.Add("sound"))!.Link!.Open();

        Assert.Equal(["privacy", "sound", "sound"], opened);
    }

    public static TheoryData<bool, int, int, int> Accents => new()
    {
        { false, 0, 120, 212 },
        { true, 0, 120, 212 },
        { false, 209, 52, 56 },
        { true, 209, 52, 56 },
        { false, 255, 241, 0 },
        { true, 255, 241, 0 },
    };

    [Theory]
    [MemberData(nameof(Accents))]
    public void TheMicrophoneThatIsOn_IsTheGlyphInTheAccentsTextOnTheAccent_ReadableUnderThePointerToo(bool dark, int red, int green, int blue)
    {
        ThemePalette palette = WindowsTheme.Of(dark, Color.FromArgb(red, green, blue));

        ToggleLook rest = MicrophoneButton.Look(on: true, hovered: false, pressed: false, palette);

        Assert.Equal(palette.Accent, rest.Fill);
        Assert.Equal(palette.AccentText, Assert.Single(rest.Layers).Colour);
        foreach ((bool hovered, bool pressed) in new[] { (true, false), (true, true) })
        {
            ToggleLook lit = MicrophoneButton.Look(on: true, hovered, pressed, palette);

            Assert.NotNull(lit.Fill);
            double atRest = ColourMath.Contrast(Assert.Single(rest.Layers).Colour, rest.Fill!.Value);
            double underPointer = ColourMath.Contrast(Assert.Single(lit.Layers).Colour, lit.Fill!.Value);
            Assert.True(
                underPointer >= atRest && underPointer >= 3.0,
                $"{lit.Layers[0].Colour} on {lit.Fill}: {underPointer:F2} against {atRest:F2} at rest");
        }
    }

    [Fact]
    public void TheMicrophoneThatIsOn_IsTheHighlightAndItsText_InHighContrast_WhateverThePointerDoes()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;

        foreach ((bool hovered, bool pressed) in new[] { (false, false), (true, false), (true, true) })
        {
            ToggleLook look = MicrophoneButton.Look(on: true, hovered, pressed, palette);

            Assert.Equal(palette.Accent, look.Fill);
            Assert.Equal(palette.AccentText, Assert.Single(look.Layers).Colour);
        }
    }

    [Fact]
    public void TheMicrophoneThatIsOff_IsTheGlyphAlone_InTheTextColour_AndTheHoverTextUnderThePointer()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Color.FromArgb(0, 120, 212));

        ToggleLook rest = MicrophoneButton.Look(on: false, hovered: false, pressed: false, palette);
        ToggleLook lit = MicrophoneButton.Look(on: false, hovered: true, pressed: false, palette);

        Assert.Null(rest.Fill);
        Assert.Null(lit.Fill);
        Assert.Equal(palette.Text, Assert.Single(rest.Layers).Colour);
        Assert.Equal(palette.HoverText, Assert.Single(lit.Layers).Colour);
        Assert.Equal(Assert.Single(rest.Layers).Glyph, Assert.Single(lit.Layers).Glyph);
    }
}

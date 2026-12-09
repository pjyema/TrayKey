// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.Animation;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Tools;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Flyout;

/// <summary>The panel that opens from the tray icon: the key, the tempo, how sure the app is, the keys that mix with it, the
/// notes it heard, what is playing and the tracks before it. It behaves like a flyout (it hides when it loses focus or on Esc) unless
/// pinned, when it stays on top as a heads-up display, and wears Windows' own flyout look. It draws whatever
/// <see cref="PanelState"/> it is handed and remembers nothing else; sections with nothing to say are not there rather than empty.</summary>
internal sealed partial class InfoPanel : Form
{
    private const int LogicalWidth = 360;
    private const int LogicalPadding = 16;
    private const int SettingsGap = 8;

    /// <summary>How wide the key's name and the line under it may be before they wrap: what is left of the panel's content beside the tile, the
    /// column's indent and the pin with its gap. Without a limit a title in a longer language pushed the pin off the panel.</summary>
    private const int TextColumnLogicalWidth = LogicalWidth - (2 * LogicalPadding) - TileLogicalSize - TextColumnIndent - IconButton.LogicalSize
        - SettingsGap;

    private const int TileLogicalSize = 72;

    private const int TextColumnIndent = 16;

    private const string SettingsGlyph = "\uE713";

    private readonly List<Font> fonts = [];
    private readonly PanelContent content;

    private readonly TableLayoutPanel stack;
    private readonly NoticeBox noticeBox;
    private readonly Label noticeTitle;
    private readonly Label noticeText;
    private readonly LinkLabel noticeLink;
    private readonly KeyTile tile;
    private readonly KeyNameLabel keyLabel;
    private readonly Label certaintyLabel;
    private readonly TableLayoutPanel tempoRow;
    private readonly Label tempoLabel;
    private readonly TableLayoutPanel mixRow;
    private readonly Label mixLabel;
    private readonly ChipStrip chips = new();
    private readonly Label notesCaption;
    private readonly NotesView notes;
    private readonly FrameClock clock;
    private readonly PanelRise rise;
    private readonly PulseDriver pulseDriver;
    private readonly Divider tracksDivider = new();
    private readonly Label nowPlayingLabel;
    private readonly Label recentCaption;
    private readonly TrackList tracks = new();
    private readonly Panel trackHost;
    private readonly Divider statusDivider = new();
    private readonly Label statusLabel;
    private readonly IconButton settingsButton;
    private readonly MicrophoneButton microphone = new();
    private readonly PinButton pin = new();
    private readonly RestingFocus restingFocus = new();
    // always: a pinned panel is shown without activation, and a tooltip otherwise shows only on the active window
    private readonly ToolTip tips = new() { ShowAlways = true };
    private readonly TableLayoutPanel footer;
    private readonly System.Windows.Forms.Timer flashTimer = new() { Interval = 2500 };

    private readonly IDisposable themeSubscription;

    private PanelState? pending;
    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private Point? anchor;
    private bool pinned;
    private bool staysOpen;
    private bool settingPin;    // the panel is putting the pin's box in step with Pinned: not the person pressing it
    private bool settingMicrophone;     // the same for the microphone's, which follows the state's source
    // Windows' Animation effects: a test says what they are, since a build machine's session may have them off
    private readonly Func<bool> readsWindowsAnimation;
    private bool windowsAnimates;                            // what it said last, read again when the theme changes
    // a pinned panel the person moved, or that opened where they had put it: it keeps its place and grows away from the screen's nearer
    // edge
    private bool sitsWherePutByHand;
    private Rectangle placed;             // where it was put, at the size it was then
    private readonly PanelMove move;
    private int layouts;     // how many times the panel laid anything out, which a frame of motion must never do (the motion tool counts them)

    public InfoPanel(TimeProvider? time = null, Func<bool>? windowsAnimation = null, Func<long>? captureTicks = null)
    {
        // before anything else: Windows' messages go through it from the first one the panel gets
        move = new PanelMove(this, () => Pinned, LetGoAt);
        readsWindowsAnimation = windowsAnimation ?? MotionPreference.WindowsAnimates;
        windowsAnimates = readsWindowsAnimation();
        clock = new FrameClock(this, time);
        notes = new NotesView(clock);
        clock.Register(notes);
        tile = new KeyTile(clock);
        pulseDriver = new PulseDriver(tile, captureTicks ?? PulseDriver.QueryPerformanceTicks);
        clock.Register(pulseDriver);        // before the tile: it hands the tile the pulse that the same frame draws
        clock.Register(tile);
        rise = new PanelRise(this);
        clock.Register(rise);
        clock.Register(DropCue = new DropCue(clock));
        Font keyFont = Own(Typeface.Of(Typeface.Title, FontStyle.Bold));
        Font messageFont = Own(Typeface.Of(Typeface.Subtitle, FontStyle.Bold));
        Font subtitle = Own(Typeface.Of(Typeface.Subtitle));
        Font body = Own(Typeface.Of(Typeface.Body));
        Font bodyBold = Own(Typeface.Of(Typeface.Body, FontStyle.Bold));
        Font caption = Own(Typeface.Of(Typeface.Caption));

        SuspendLayout();
        Text = DisplayText.AppName;
        AccessibleName = DisplayText.AppName;
        AccessibleRole = AccessibleRole.Dialog;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        KeyPreview = true;
        Padding = new Padding(LogicalPadding);
        ClientSize = new Size(LogicalWidth, 200);

        noticeTitle = NewLabel(bodyBold);
        noticeText = NewLabel(body);
        noticeTitle.AutoSize = noticeText.AutoSize = false;   // docked, and wrapping: their height is set from the text
        noticeTitle.Dock = DockStyle.Top;
        noticeText.Dock = DockStyle.Top;
        noticeLink = new LinkLabel
        {
            AutoSize = false,
            Dock = DockStyle.Top,
            Font = body,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Padding = new Padding(0, 6, 0, 0),
            Visible = false,
        };
        noticeLink.LinkClicked += (_, _) => PressNoticeLink();
        noticeBox = new NoticeBox { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 0, 0, 12), Visible = false };
        noticeBox.Controls.Add(noticeLink);
        noticeBox.Controls.Add(noticeText);
        noticeBox.Controls.Add(noticeTitle);

        keyLabel = new KeyNameLabel
        {
            AutoSize = true,
            Font = keyFont,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4),
            UseMnemonic = false,
            MaximumSize = new Size(TextColumnLogicalWidth, 0)
        };
        certaintyLabel = NewLabel(body);
        certaintyLabel.MaximumSize = new Size(TextColumnLogicalWidth, 0);
        var textColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(TextColumnIndent, 0, 0, 0),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };
        textColumn.Controls.Add(keyLabel);
        textColumn.Controls.Add(certaintyLabel);

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, TileLogicalSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tile.Size = new Size(TileLogicalSize, TileLogicalSize);
        tile.Margin = new Padding(0, 4, 0, 0);

        // The pin sits at the top right, its top level with the tile's and its right edge on the content edge, where the gear's is.
        pin.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        pin.Margin = new Padding(SettingsGap, 4, 0, 0);
        pin.CheckedChanged += (_, _) =>
        {
            if (!settingPin)
            {
                Pinned = pin.Checked;
                PinToggled?.Invoke(this, pinned);
            }
        };
        header.Controls.Add(tile, 0, 0);
        header.Controls.Add(textColumn, 1, 0);
        header.Controls.Add(pin, 2, 0);

        tempoLabel = NewLabel(subtitle);

        tempoRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 8),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        tempoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tempoLabel.Anchor = AnchorStyles.Left;
        tempoRow.Controls.Add(tempoLabel, 0, 0);

        mixLabel = NewLabel(body);
        mixLabel.Anchor = AnchorStyles.Left;
        chips.Anchor = AnchorStyles.Left;
        chips.Margin = new Padding(12, 0, 0, 0);
        mixRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        mixRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mixRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mixRow.Controls.Add(mixLabel, 0, 0);
        mixRow.Controls.Add(chips, 1, 0);

        notesCaption = NewLabel(caption);
        notes.Dock = DockStyle.Fill;
        notes.Height = 84;
        notes.Margin = new Padding(0, 0, 0, 12);

        nowPlayingLabel = NewLabel(body);
        nowPlayingLabel.AutoEllipsis = true;
        nowPlayingLabel.AutoSize = false;
        nowPlayingLabel.Dock = DockStyle.Fill;
        nowPlayingLabel.Height = 24;
        recentCaption = NewLabel(caption);
        // The list sits in a host of its own so that the layout sees a fixed height: a ListBox left to itself
        // would ask for room for every one of its rows.
        tracks.Dock = DockStyle.Fill;
        trackHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), Height = 30 };
        trackHost.Controls.Add(tracks);
        var tracksBar = new ThinScrollBar { Dock = DockStyle.Right, Width = Spacing.M, Visible = false };       // after the list, so it docks first
        trackHost.Controls.Add(tracksBar);
        tracks.AttachBar(tracksBar);
        tracks.TrackChosen += (_, entry) => TrackChosen?.Invoke(this, entry);
        tracksDivider.Margin = new Padding(0, 4, 0, 12);
        statusDivider.Margin = new Padding(0, 4, 0, 8);

        // The footer, as in Windows 11's Quick Settings: the status on the left, the microphone and the settings gear on the right. The status
        // is two lines that wrap, not one that runs off the panel: a long device name plus the model note is longer than
        // the panel is wide, and now it has the two buttons' room to keep clear of.
        statusLabel = NewLabel(caption);
        statusLabel.MaximumSize = new Size(LogicalWidth - (2 * LogicalPadding) - (2 * (IconButton.LogicalSize + SettingsGap)), 0);
        statusLabel.Anchor = AnchorStyles.Left;
        microphone.Anchor = AnchorStyles.Right;
        microphone.Margin = new Padding(SettingsGap, 0, 0, 0);
        microphone.CheckedChanged += (_, _) =>
        {
            if (!settingMicrophone)
            {
                MicrophoneToggled?.Invoke(this, microphone.Checked);
            }
        };
        settingsButton = new IconButton(SettingsGlyph)
        {
            Anchor = AnchorStyles.Right,
            Margin = new Padding(SettingsGap, 0, 0, 0),
        };
        settingsButton.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        content = new PanelContent(
            new PanelContent.Parts(
                noticeBox, noticeTitle, noticeText, noticeLink, tile, keyLabel, certaintyLabel, tempoRow, tempoLabel, mixRow, mixLabel,
                chips, notesCaption, notes, tracksDivider, nowPlayingLabel, recentCaption, tracks, trackHost, statusDivider, statusLabel),
            keyFont, messageFont, this, () => windowsAnimates);
        ApplyText();
        footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(statusLabel, 0, 0);
        footer.Controls.Add(microphone, 1, 0);
        footer.Controls.Add(settingsButton, 2, 0);

        stack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Color.Transparent, Margin = Padding.Empty };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (Control section in new Control[]
        {
            noticeBox, header, tempoRow, mixRow, notesCaption, notes, tracksDivider, nowPlayingLabel, recentCaption, trackHost, statusDivider, footer,
        })
        {
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(section, 0, stack.RowCount++);
        }

        restingFocus.AccessibleName = DisplayText.AppName;      // what a screen reader says as the panel opens
        Controls.Add(restingFocus);        // before the stack, so it is first in the tab order
        Controls.Add(stack);
        Controls.Add(DropCue);
        move.Attach();
        Layout += (_, _) => layouts++;
        stack.Layout += (_, _) => layouts++;
        flashTimer.Tick += (_, _) => EndFlash();
        ResumeLayout(performLayout: false);

        // Everything above is in logical (96 DPI) units. Scale it now, once, so that from here on every size is in
        // device pixels: what Apply sets from the state (heights, the notice's wrapping) would otherwise be scaled
        // a second time when WinForms got round to it, and the panel would come out twice as tall at 200 %.
        PerformAutoScale();

        ApplyTheme();
        Apply(new PanelState());
        themeSubscription = WindowsTheme.Follow(this, ApplyTheme);
    }

    /// <summary>Stays on top and does not hide on focus loss: the person's setting, shown by the pin at the top right and by the tray
    /// menu's <i>Keep panel on top</i>.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Pinned
    {
        get => pinned;
        set
        {
            pinned = value;
            if (!value)
            {
                sitsWherePutByHand = false;      // unpinned it is a flyout again, and goes back to the tray
                PinnedPlace = null;
            }

            TopMost = KeepsOpen;
            settingPin = true;
            try
            {
                pin.Checked = value;
            }
            finally
            {
                settingPin = false;
            }

            ApplyPinTip();
        }
    }

    /// <summary>Rises into place whether or not the person's motion settings allow it, so that the opening film can film the rise with the content
    /// of the panel standing still. Never set by the app.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool RiseWhateverTheMotion { get; set; }

    /// <summary>Behaves as pinned (on top, shown without activation, not hidden on focus loss) without the pin showing it: the snapshot tool and
    /// the tests keep a panel open this way, so the pin is drawn at rest, as people see it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool StaysOpen
    {
        get => staysOpen;
        set
        {
            staysOpen = value;
            TopMost = KeepsOpen;
        }
    }

    private bool KeepsOpen => pinned || staysOpen;

    internal string PinToolTip => tips.GetToolTip(pin) ?? string.Empty;

    /// <summary>Whether the microphone's toggle can be pressed: off while the app is switching, so a second press cannot cross the first.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool MicrophoneEnabled
    {
        get => microphone.Enabled;
        set => microphone.Enabled = value;
    }

    internal MicrophoneButton MicrophoneToggle => microphone;

    /// <summary>The link under the notice, for the tests: it is shown when the notice has one.</summary>
    internal LinkLabel NoticeLinkLabel => noticeLink;

    /// <summary>Presses the notice's link as a click on it would.</summary>
    internal void PressNoticeLink() => content.OpenNoticeLink();

    /// <summary>Where the person put the pinned panel (its top-left corner), which it opens at while it stays pinned and the place still lies
    /// wholly on a screen; <c>null</c>: near the tray. The tray sets it from the settings and saves what <see cref="PlaceMoved"/> says.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Point? PinnedPlace { get; set; }

    /// <summary>A pinned panel was dragged somewhere and let go: its top-left corner now.</summary>
    public event EventHandler<Point>? PlaceMoved;

    /// <summary>The person pressed the pin: true to keep the panel on top, false to stop. <see cref="Pinned"/> already says so.</summary>
    public event EventHandler<bool>? PinToggled;

    public event EventHandler? SettingsRequested;

    /// <summary>The person pressed the microphone: true to listen through it, false to go back to this PC's sound. The panel does not change
    /// the source itself: the app does, and hands back a state whose <see cref="PanelState.Source"/> says what happened.</summary>
    public event EventHandler<bool>? MicrophoneToggled;

    public event EventHandler<TrackEntry>? TrackChosen;

    protected override bool ShowWithoutActivation => KeepsOpen;

    /// <summary>The panel's animation clock: it runs only while the panel is on screen and something moves. Internal for the tests and the
    /// motion tool.</summary>
    internal FrameClock Clock => clock;
    internal DropCue DropCue { get; }

    internal KeyTile Tile => tile;

    internal NotesView Notes => notes;

    internal long NotesBarsDrawn => notes.BarsDrawn;

    /// <summary>Has the clock's ticks and views, and the tile's and the notes' paints, timed into <paramref name="timings"/> (the motion tool's
    /// stopwatch), or stops timing them when it is null.</summary>
    internal void AttachTimings(FrameTimings? timings)
    {
        clock.Timings = timings;
        tile.Timings = timings;
        notes.Timings = timings;
    }

    internal Rectangle TileScreenBounds => tile.RectangleToScreen(tile.ClientRectangle);

    internal Rectangle NotesScreenBounds => notes.RectangleToScreen(notes.ClientRectangle);

    /// <summary>How many layout passes the panel and its stack have made: a frame of motion makes none.</summary>
    internal int LayoutCount => layouts;

    /// <summary>The pulse the key tile's light follows, read a frame at a time by the panel's clock while the tile moves, or <c>null</c> for none:
    /// the panel is hidden, the person turned the light off, or
    /// motion is not allowed. The panel never makes one; the tray gives it one while it is wanted
    /// (<c>TrayApplicationContext.PulseWanted</c>). Lays nothing out.</summary>
    public void UsePulse(LivePulse? pulse) => pulseDriver.Pulse = pulse;

    /// <summary>The notes of the last three seconds, five times a second, or none: the notes view follows them and goes back to the 15 s profile
    /// when they stop. Goes straight to the view and lays nothing out, which is what lets it run five times a second.</summary>
    public void ShowLiveNotes(PitchProfile? live) => notes.SetLive(live);

    /// <summary>Hands the notes view a new 15 s pitch profile and nothing else: no state, no layout. The motion tool feeds it the way a
    /// reading would.</summary>
    internal void UpdateNotes(PitchProfile? pitch)
    {
        content.UpdatePitch(pitch);
    }

    /// <summary>Opens the panel against the taskbar's edge, near <paramref name="click"/> (the tray icon just clicked, or the pointer if
    /// none is given).</summary>
    public void ShowNearTray(Point? click = null)
    {
        anchor = click ?? Cursor.Position;
        LayOutPending();
        if (Pinned && PinnedPlace is { } saved && PanelPlacement.Restore(saved, Size,
            [.. Screen.AllScreens.Select(screen => screen.WorkingArea)]) is { } place)
        {
            Location = place;
            (sitsWherePutByHand, placed) = (true, Bounds);      // where the person put it, if it still fits on a screen
        }
        else
        {
            sitsWherePutByHand = false;
            Reposition();
            if (!Visible && (content.AnimationOn || RiseWhateverTheMotion))
            {
                rise.Begin(Location, PanelRise.DistanceAt(DeviceDpi));      // a flyout opening comes up into its place
            }
        }

        Show();
        if (!KeepsOpen)
        {
            Activate();
        }

        if (rise.IsRising)
        {
            clock.Wake();
        }
    }

    /// <summary>Draws a state. A hidden panel only remembers the latest one and lays it out when it opens: a reading every few seconds costs a
    /// hidden panel no layout at all, and a visible one no flicker.</summary>
    public void ShowState(PanelState newState)
    {
        if (!Visible)
        {
            pending = newState;
            return;
        }

        pending = null;
        Apply(newState);
        Reposition();
    }

    /// <summary>Lays out the state that came while the panel was hidden. Done as it opens; the snapshot tool and the tests do it to look
    /// at a panel they do not show.</summary>
    public void LayOutPending()
    {
        if (pending is { } waiting)
        {
            pending = null;
            Apply(waiting);
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            LayOutPending();      // shown by something other than ShowNearTray
            ActiveControl = restingFocus;      // not the gear it was last left on: Space would open Settings by itself
        }
        else
        {
            ShowDropCue(false);      // a drag that was over it goes on without it
            rise.Finish();      // hidden while it rose: at its place for the next time
            clock.Stop();       // a hidden panel has no timer running: M6, and the notes view and the tile stop asking
            notes.PanelHidden();
            tile.PanelHidden();
        }
    }

    public void Flash(string message)
    {
        content.Flash = message;
        content.RenderStatus();
        flashTimer.Stop();
        flashTimer.Start();
    }

    private void EndFlash()
    {
        flashTimer.Stop();
        content.Flash = null;
        content.RenderStatus();
    }

    private void Apply(PanelState next)
    {
        SuspendLayout();
        stack.SuspendLayout();
        try
        {
            SyncMicrophone(next.Source == AudioSource.Microphone);
            content.Apply(next);
        }
        finally
        {
            stack.ResumeLayout(performLayout: true);
            ResumeLayout(performLayout: true);
        }

        FitToContent();
    }

    private void SyncMicrophone(bool on)
    {
        settingMicrophone = true;
        try
        {
            microphone.Checked = on;
        }
        finally
        {
            settingMicrophone = false;
        }
    }

    private void FitToContent()
    {
        int width = LogicalToDeviceUnits(LogicalWidth);
        content.SizeNotice();
        int height = stack.GetPreferredSize(new Size(width - Padding.Horizontal, 0)).Height + Padding.Vertical;
        if (ClientSize != new Size(width, height))
        {
            ClientSize = new Size(width, height);
        }
    }

    /// <summary>Places the panel against the taskbar's edge, where it was opened from; a panel that grows keeps its edge. One the person put
    /// somewhere keeps its place instead and grows away from the nearer edge of its screen.</summary>
    private void Reposition()
    {
        if (sitsWherePutByHand)
        {
            Screen home = Screen.FromRectangle(placed);
            Location = PanelPlacement.Keep(placed, Size, home.WorkingArea);
            placed = Bounds;
            return;
        }

        Point click = anchor ?? Cursor.Position;
        Screen screen = Screen.FromPoint(click);
        Point target = PanelPlacement.Locate(screen.Bounds, screen.WorkingArea, click, Size, LogicalToDeviceUnits(PanelPlacement.FlyoutGap));
        if (rise.IsRising)
        {
            rise.Retarget(target);      // grown while rising: the new place is where it arrives
        }
        else
        {
            Location = target;
        }
    }

    /// <summary>Reads Windows' palette once and applies it to every colour on the panel and its frame; the palette is kept for the state's own
    /// colours, which must not go back to the registry for it.</summary>
    private void ApplyTheme()
    {
        palette = WindowsTheme.Palette;
        windowsAnimates = readsWindowsAnimation();      // this runs when Windows' Accessibility settings change, Animation effects among them
        content.ApplyAnimation();
        content.ApplyPalette(palette);
        BackColor = palette.Surface;
        stack.BackColor = palette.Surface;

        settingsButton.Palette = palette;
        microphone.Palette = palette;
        pin.Palette = palette;
        DropCue.Palette = palette;

        if (IsHandleCreated)
        {
            DwmWindow.Apply(Handle, palette, WindowsTheme.IsDark);
        }

        Invalidate(invalidateChildren: true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.Apply(Handle, palette, WindowsTheme.IsDark);
        DwmWindow.DisableTransitions(Handle);

        // OLE registers a drop target only on a single-threaded apartment (the tray's); on another thread (a test host's) it would throw.
        AllowDrop = Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;
    }

    protected override void SetVisibleCore(bool value) => Reveal.SetVisible(this, value, base.SetVisibleCore);

    private void LetGoAt(Point place)
    {
        (sitsWherePutByHand, placed, PinnedPlace) = (true, Bounds, place);
        PlaceMoved?.Invoke(this, place);
    }

    protected override void WndProc(ref Message m)
    {
        move.Observe(m);
        base.WndProc(ref m);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!KeepsOpen)
        {
            Hide();
        }
    }

    /// <summary>Esc closes the panel, pinned or not: the way out for a person using the keyboard.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Hide();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closing the panel only hides it; the app lives in the tray.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            themeSubscription.Dispose();
            clock.Dispose();
            flashTimer.Dispose();
            tips.Dispose();
            fonts.ForEach(font => font.Dispose());
        }

        base.Dispose(disposing);
    }

    private Font Own(Font font)
    {
        fonts.Add(font);
        return font;
    }

    private static Label NewLabel(Font font) => new()
    {
        AutoSize = true,
        Font = font,
        BackColor = Color.Transparent,
        Margin = new Padding(0, 0, 0, 4),
        UseMnemonic = false,
    };

    /// <summary>The words that do not come with a reading: captions, tooltips and what a screen reader says of the buttons. The constructor calls
    /// it, and so does a change of language; the words a reading changes are set by <see cref="ShowState"/>.</summary>
    public void ApplyText()
    {
        pin.ApplyText();
        ApplyPinTip();
        microphone.ApplyText();
        tips.SetToolTip(microphone, Strings.Panel_MicrophoneDescription);
        mixLabel.Text = Strings.Panel_MixesWith;
        notesCaption.Text = Strings.Panel_Notes;
        recentCaption.Text = Strings.Panel_RecentTracks;
        tracks.ApplyText();
        notes.ApplyText();
        settingsButton.AccessibleName = Strings.Panel_Settings;
        settingsButton.AccessibleDescription = Strings.Panel_SettingsDescription;
        tips.SetToolTip(settingsButton, Strings.Panel_Settings);
    }

    /// <summary>The tooltip a control has, or an empty text: for tests that look at every word the panel can show.</summary>
    internal string ToolTipOf(Control control) => tips.GetToolTip(control) ?? string.Empty;

    private void ApplyPinTip() => tips.SetToolTip(pin, pinned ? Strings.Panel_StopKeepingOnTop : Strings.Panel_KeepOnTop);
}

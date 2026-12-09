// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Core.Song;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>
/// The window a song is analysed in: a normal, resizable window with a button in the taskbar, which shows what the whole-song analysis found.
/// It is the tray's panel grown into a window: the same tile, notes and key chips at the top (<c>AnalysisWindow.Header.cs</c>), the song's own views
/// below them as three modules, Song, Chords and Tempo, in a scroll viewport (<c>AnalysisWindow.Song.cs</c>), and a foot that does not scroll
/// (<c>AnalysisWindow.Foot.cs</c>) with the player and what the window does as a
/// whole. Nothing is laid out by a container: <see cref="AnalysisLayout"/> works every rectangle out from the client size, the DPI and the sizes
/// text decides, on a new state, a resize and a change of DPI, never on a frame (<c>AnalysisWindow.Layout.cs</c>). Built like
/// <see cref="Preferences.SettingsWindow"/> and the welcome: in logical units with the layout suspended and scaled once, shown cloaked and
/// revealed once, every word set by <see cref="ApplyText"/>, and a <see cref="RestingFocus"/> first in the tab order so that Space never presses a
/// button by itself. It is in one of four states: analysing (the tile searching, the stages as chips, <i>Cancel</i>), done (the key, the BPM,
/// how sure, the keys that mix with it, where the key changes, the notes and what was found of the chords), or a plain message with a way to
/// open another file (unreadable, too long, silent, stopped, failed). It holds a <see cref="SongReport"/> and never the samples. Nothing moves
/// except the tile (searching while it analyses, then its one glow), on a frame clock that runs only then, on screen, and when motion is allowed.
/// </summary>
internal sealed partial class AnalysisWindow : Form
{
    internal const int LogicalWidth = 1100;
    /// <summary>The header and foot take 252, so the viewport is this less 252. The three modules are 514 tall: the title line from its font (32),
    /// the hint line (16), the experimental line (20), the line under it for chords the model is unsure of (20), and the 6 the ruler over the
    /// chord blocks needs.</summary>
    internal const int LogicalHeight = 766;
    internal const int MinimumLogicalWidth = 760;

    /// <summary>The fixed header (188 logical pixels) and foot (64) leave 312 for the modules, enough for the song's whole outline.</summary>
    internal const int MinimumLogicalHeight = 560;

    /// <summary>The notes shown are those of the first stretch of the song that has any: the first measurement, at 0 s, never has (it has no music
    /// behind it yet). Looked for in this many seconds.</summary>
    private const double NotesSearchSeconds = 30;

    private readonly AnalysisBindings bindings;
    private readonly Func<bool> readsWindowsAnimation;
    private readonly FrameClock clock;
    private readonly DropCue dropCue;
    private readonly List<Font> fonts = [];
    private readonly Icon? appIcon = AppIcon.Load();
    private readonly IDisposable themeSubscription;
    private readonly RestingFocus restingFocus = new();
    private readonly Label fileLabel = new();
    private ScrollViewport scroller = null!;
    private readonly AnalysisLoadingView loading = new();
    private readonly TimeProvider time;
    private System.Windows.Forms.Timer? elapsedTimer;
    private long analysingSince;
    private double elapsedShown;
    private Font keyFont;
    private Font messageFont;

    private ThemePalette palette = WindowsTheme.Palette;
    private bool windowsAnimates;
    private bool built;
    private string fileName = string.Empty;
    private SongReport? report;
    private AnalysisProblem? problem;
    private bool analysing;

    /// <param name="bindings">What the window needs from the app: the settings, the kind of key detector, the detectors and the log.</param>
    /// <param name="time">The frame clock's time: a test steps it by hand, and then no thread ticks.</param>
    /// <param name="windowsAnimation">Whether Windows' <i>Animation effects</i> are on, since a build machine's session may have them off.</param>
    public AnalysisWindow(AnalysisBindings bindings, TimeProvider? time = null, Func<bool>? windowsAnimation = null)
    {
        this.bindings = bindings;
        this.time = time ?? TimeProvider.System;
        readsWindowsAnimation = windowsAnimation ?? MotionPreference.WindowsAnimates;
        windowsAnimates = readsWindowsAnimation();
        clock = new FrameClock(this, time);
        dropCue = new DropCue(clock);
        clock.Register(dropCue);

        keyFont = Own(Typeface.Strong(Typeface.Title));
        messageFont = Own(Typeface.Strong(Typeface.Subtitle));
        Font = Own(Typeface.Of(Typeface.Body));

        SuspendLayout();
        Text = Strings.Analysis_TitleBare;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        ShowInTaskbar = true;
        Icon = appIcon;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        MinimumSize = new Size(MinimumLogicalWidth, MinimumLogicalHeight);
        ClientSize = new Size(LogicalWidth, LogicalHeight);

        tile = new KeyTile(clock) { Name = "KeyTile" };
        clock.Register(new SongPulseDriver(tile, PulseAt, PulseDriver.QueryPerformanceTicks));      // before the tile, which draws what it hands over
        clock.Register(tile);
        notes = new NotesView(clock) { Name = "AnalysisNotes" };
        clock.Register(notes);
        loading.CancelRequested += (_, _) => CancelRequested?.Invoke(this, EventArgs.Empty);
        loading.OpenAnotherRequested += (_, _) => OpenAnotherRequested?.Invoke(this, EventArgs.Empty);

        BuildTitle();
        BuildHeader();
        BuildModules();
        BuildFoot();
        BuildVolume();
        BuildBody();
        restingFocus.Name = "RestingFocus";
        Controls.Add(restingFocus);
        BuildKeys();
        ResumeLayout(performLayout: false);

        // Everything above is in logical units; scale it once, so that the sizes set below are in device pixels and are not scaled twice.
        PerformAutoScale();
        MinimumSize = SizeFromClientSize(new Size(LogicalToDeviceUnits(MinimumLogicalWidth), LogicalToDeviceUnits(MinimumLogicalHeight)));
        FitToScreen();

        ApplyTheme();
        themeSubscription = WindowsTheme.Follow(this, ApplyTheme);
        built = true;
        ApplyText();
    }

    /// <summary>The person asked to open another file with the button.</summary>
    public event EventHandler? OpenAnotherRequested;

    /// <summary>The person pressed <i>Cancel</i> while the song was analysed.</summary>
    public event EventHandler? CancelRequested;

    /// <summary>A song was dropped on the window: its path. The host opens it, stopping the analysis of the file before.</summary>
    public event EventHandler<string>? FileDropped;

    /// <summary>What a drop of <paramref name="data"/> would do: copy for one file the app decodes, nothing for anything else (several files,
    /// text, a kind it cannot read), so the pointer says no before the person lets go.</summary>
    internal static DragDropEffects DropEffectFor(System.Windows.Forms.IDataObject? data) => SongDrop.EffectFor(data);

    /// <summary>Hands a dropped song to whoever opens songs; anything that is not one is let go of.</summary>
    internal void DropFiles(System.Windows.Forms.IDataObject? data)
    {
        if (SongDrop.OneSong(data) is { } path)
        {
            FileDropped?.Invoke(this, path);
        }
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        drgevent.Effect = DropEffectFor(drgevent.Data);
        ShowDropCue(drgevent.Effect != DragDropEffects.None);
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        ShowDropCue(false);
    }

    /// <summary>Shows or hides the cue that says a song dragged over the window would be analysed: a ring and a pill, faded in when motion is
    /// allowed. It lays nothing out.</summary>
    internal void ShowDropCue(bool on) => dropCue.Cue(on, on && TileMayMove(bindings.Settings()));

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        drgevent.Effect = DropEffectFor(drgevent.Data);
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        ShowDropCue(false);
        DropFiles(drgevent.Data);
    }

    internal bool IsAnalysing => analysing;

    internal AnalysisProblem? Problem => problem;

    internal SongReport? Report => report;

    internal string FileName => fileName;

    internal FrameClock Clock => clock;

    internal DropCue DropCue => dropCue;

    internal AnalysisLoadingView Loading => loading;

    internal StageChips Stages => loading.Stages;

    internal bool ElapsedTimerRunning => elapsedTimer?.Enabled == true;

    internal KeyTile Tile => tile;

    internal NotesView Notes => notes;

    internal FluentButton OpenButton => openButton;

    /// <summary>The song is being read and analysed: the tile searches, and the chips say which stages are waiting, working and done, with
    /// <i>Cancel</i>. Everything a previous song showed is gone.</summary>
    public void ShowAnalysing(string file)
    {
        fileName = Path.GetFileName(file);
        ResetPlayback(file);
        report = null;
        problem = null;
        analysing = true;
        loading.ShowAnalysing();
        analysingSince = time.GetTimestamp();
        ShowElapsed();
        Render();
    }

    /// <summary>A stage has started or ended (they are told in order, the first being the reading). Once the notes have started every stage that
    /// will run has: a chip still waiting is for a stage this copy does not have (no beat model, no chord model), and leaves the row.</summary>
    public void ShowStage(SongProgress step)
    {
        if (!analysing || step.Stage == SongStage.Done)
        {
            return;
        }

        Stages.Set(step.Stage, step.Finished ? ChipState.Done : ChipState.Working);
        if (step is { Stage: SongStage.Notes, Finished: false })
        {
            foreach (SongStage stage in new[] { SongStage.Beats, SongStage.Chords }.Where(stage => Stages.StateOf(stage) == ChipState.Waiting))
            {
                Stages.LeaveOut(stage);
            }

            LayOut();
        }
    }

    /// <summary>Writes the time so far into the working line (the last time it had, once the analysis is over).</summary>
    internal void ShowElapsed()
    {
        if (analysing)
        {
            elapsedShown = time.GetElapsedTime(analysingSince).TotalSeconds;
        }

        loading.Working.Text = Words.Format(Strings.Analysis_Working, TimeText(elapsedShown));
    }

    /// <summary>The analysis is done: the window shows what it found.</summary>
    public void ShowReport(SongReport found)
    {
        report = found;
        problem = null;
        analysing = false;
        Render();
    }

    /// <summary>There is nothing to show for the song: a plain message instead.</summary>
    public void ShowProblem(AnalysisProblem why)
    {
        ResetPlayback(null);
        report = null;
        problem = why;
        analysing = false;
        Render();
    }

    /// <summary>Every word the window has, in the language the app speaks now: the constructor builds with it and a change of language calls it
    /// again.</summary>
    public void ApplyText()
    {
        loading.ApplyText();
        ShowElapsed();       // the working line is a sentence with a time in it: written again in the new language, whatever the state
        ApplyHeaderText();
        ApplyFootText();
        ApplySongText();
        transport.ApplyText();
        Render();
    }

    /// <summary>Takes what is set now (the notation, the accidentals, whether to say how sure, whether to move) and draws again.</summary>
    public void SyncSettings()
    {
        ApplyTheme();
        Render();
    }

    protected override void SetVisibleCore(bool value) => Reveal.SetVisible(this, value, base.SetVisibleCore);

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            ShowDropCue(false);
        }

        UpdateMotion();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayOut();
        UpdateMotion();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        // Dropping a file registers the window with OLE, which only a single-threaded apartment can do: the app's UI thread is one, and a test
        // host's thread is not, where asking would throw as the handle is made.
        AllowDrop = Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;
        base.OnHandleCreated(e);
        DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        restingFocus.Focus();
        LayOut();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            built = false;
            themeSubscription.Dispose();
            clock.Dispose();
            tips.Dispose();
            foreach (AnalysisModule module in Modules)
            {
                module.Dispose();
            }

            elapsedTimer?.Dispose();
            fonts.ForEach(font => font.Dispose());
            appIcon?.Dispose();
        }

        base.Dispose(disposing);
    }

    private Font Own(Font font)
    {
        fonts.Add(font);
        return font;
    }

    private void BuildTitle()
    {
        fileLabel.Name = "AnalysisFile";
        fileLabel.Font = Own(Typeface.Strong(Typeface.Subtitle));
        fileLabel.AutoSize = false;     // the layout pass gives it the height its font needs
        fileLabel.AutoEllipsis = true;
        fileLabel.UseMnemonic = false;
        fileLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(fileLabel);
    }

    private void BuildBody()
    {
        scroller = new ScrollViewport(modulesHost) { Name = "AnalysisScroller", TabStop = false };
        Controls.Add(scroller);
        Controls.Add(loading);
        Controls.Add(dropCue);
    }

    /// <summary>The window as large as it is meant to be at this scale, held within the working area of the screen the pointer is on, and centred
    /// there.</summary>
    private void FitToScreen()
    {
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size wanted = SizeFromClientSize(new Size(LogicalToDeviceUnits(LogicalWidth), LogicalToDeviceUnits(LogicalHeight)));
        Size = new Size(Math.Min(wanted.Width, area.Width), Math.Min(wanted.Height, area.Height));
        Location = new Point(area.Left + ((area.Width - Width) / 2), area.Top + ((area.Height - Height) / 2));
    }

    private void ApplyTheme()
    {
        palette = WindowsTheme.Palette;
        windowsAnimates = readsWindowsAnimation();
        ThemePalette onBase = AnalysisGround.On(palette, palette.Base);
        BackColor = palette.Base;
        ForeColor = palette.Text;
        foot.BackColor = palette.Surface;
        fileLabel.ForeColor = palette.Text;
        ApplyHeaderTheme(onBase);
        scroller.Palette = onBase;
        ApplySongTheme();
        loading.Palette = onBase;
        dropCue.Palette = onBase;
        openButton.Palette = palette;
        foot.Invalidate();
        if (IsHandleCreated)
        {
            DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
        }

        UpdateMotion();
    }

    /// <summary>Motion and the timers follow the state: the tile may move while the window is on screen and both the person's <i>Animate</i>
    /// setting and Windows' <i>Animation effects</i> allow it, and searches while a song is analysed; the elapsed time ticks only while a song
    /// is analysed on screen. Otherwise nothing here moves, and the clock is stopped.</summary>
    private void UpdateMotion()
    {
        if (!built)
        {
            return;       // a size set while the window is made
        }

        TraySettings settings = bindings.Settings();
        tile.Animate = TileMayMove(settings);
        tile.Motion = analysing ? TileMotion.Searching : playing && tile.Animate ? TileMotion.Playing : TileMotion.Still;

        // While a song plays the light follows its beat, as the panel's follows the room's; a person who turned the light off, or has no motion,
        // gets the plain tile. The notes glide to each new chord's instead of jumping, when motion is allowed.
        tile.Follows = playing && tile.Animate ? settings.LightFollows : LightFollows.Off;
        tile.LightDelay = bindings.LightDelay();
        notes.Animate = tile.Animate;
        UpdateElapsedTimer();
        UpdateFollow();
        if (!tile.Animate && Following != PlaybackFollow.Clock)
        {
            clock.Stop();
        }
    }

    /// <summary>The pulse of the song at the player's position, for the tile's light; none while nothing plays or the light is off.</summary>
    private PulseState? PulseAt(long nowTicks) =>
        playing && player is not null && songPulse is not null && tile.Follows != LightFollows.Off
            ? songPulse.At(player.Position, nowTicks, seeks)
            : null;

    /// <summary>The tile may move while the window is on screen and both the person's <i>Animate</i> setting and Windows' <i>Animation
    /// effects</i> allow it.</summary>
    private bool TileMayMove(TraySettings settings) => OnScreen && settings.AnimatePanel && windowsAnimates;

    private void UpdateElapsedTimer()
    {
        if (!analysing || !OnScreen)
        {
            elapsedTimer?.Stop();
            return;
        }

        elapsedTimer ??= MakeElapsedTimer();
        if (!elapsedTimer.Enabled)
        {
            ShowElapsed();
            elapsedTimer.Start();
        }
    }

    private System.Windows.Forms.Timer MakeElapsedTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => ShowElapsed();
        return timer;
    }

    /// <summary>Lays the state out in words and pictures: what is shown depends on the state alone.</summary>
    private void Render()
    {
        TraySettings settings = bindings.Settings();
        Text = fileName.Length == 0 ? Strings.Analysis_TitleBare : Words.Format(Strings.Analysis_Title, fileName);
        AccessibleName = Text;
        fileLabel.Text = Path.GetFileNameWithoutExtension(fileName);
        fileLabel.AccessibleName = fileName;
        bool done = report is not null;
        bool noResult = analysing || problem is not null;
        header.Visible = modulesHost.Visible = scroller.Visible = done;
        loading.Visible = noResult;
        foot.Visible = openButton.Visible = done;
        transport.Visible = done;
        fileLabel.TextAlign = noResult ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;

        // The tile may move before it is told of a key: a key that arrives while it searches is its one glow.
        tile.Animate = TileMayMove(settings);
        if (noResult)
        {
            tile.Set(KeyGlyphs.Idle, CamelotBadge.IdleColour, settings.Notation, faded: true, Strings.Panel_NoKeyYet);
        }

        if (problem is { } why)
        {
            loading.ShowProblem(ProblemText(why));
        }

        if (done)
        {
            loading.ShowNothing();
            RenderResults(report!, settings);
        }

        UpdateMotion();
        LayOut();
    }

    private void RenderResults(SongReport found, TraySettings settings)
    {
        if (!ReferenceEquals(pulseReport, found))
        {
            pulseReport = found;
            songPulse = new SongPulse(found.BeatSeconds, found.Waveform);      // its loud level is worked out once for the report
        }

        FillHeader(found, settings);
        RenderSong(found, found.Key?.Key, settings.Accidentals);
    }

    /// <summary>"A minor, then E major from 2:41, then A minor from 4:34", or nothing when the key never changes.</summary>
    private static string SectionsText(IReadOnlyList<KeySection> sections, Accidentals accidentals)
    {
        if (sections.Count < 2)
        {
            return string.Empty;
        }

        string text = DisplayText.KeyName(sections[0].Key, accidentals);
        for (int i = 1; i < sections.Count; i++)
        {
            string next = DisplayText.KeyName(sections[i].Key, accidentals);
            text = Words.Format(Strings.Analysis_KeyChange, text, next, TimeText(sections[i].StartSeconds));
        }

        return text;
    }

    private static PitchProfile? FirstNotes(NotesTimeline timeline)
    {
        for (double at = 0; at <= NotesSearchSeconds; at += NotesTimeline.IntervalSeconds)
        {
            if (timeline.At(at) is { } profile)
            {
                return profile;
            }
        }

        return null;
    }

    private static string ProblemText(AnalysisProblem why) => why switch
    {
        AnalysisProblem.Unreadable => Strings.Analysis_ErrorUnreadable,
        AnalysisProblem.TooLong => Words.Format(Strings.Analysis_ErrorTooLong, (int)(SongAnalyzer.LongestSeconds / 60)),
        AnalysisProblem.Silent => Strings.Analysis_ErrorSilent,
        AnalysisProblem.Stopped => Strings.Analysis_ErrorStopped,
        _ => Strings.Analysis_ErrorFailed,
    };

    /// <summary>The same with a tenth of a second when <paramref name="tenths"/> is set: <c>0:12.3</c>, <c>1:02:03.5</c>. A tip and the chord editor
    /// use it, since a chord can last less than a second.</summary>
    internal static string TimeText(double seconds, bool tenths)
    {
        if (!tenths)
        {
            return TimeText(seconds);
        }

        long inTenths = (long)Math.Round(Math.Max(0, seconds) * 10, MidpointRounding.AwayFromZero);
        return TimeText(inTenths / 10) + "." + (inTenths % 10).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A length or a time in the song as a person reads it: <c>4:34</c>, or <c>1:02:03</c> from an hour.</summary>
    internal static string TimeText(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, Math.Round(seconds)));
        return span.TotalHours >= 1
            ? span.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : span.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }
}

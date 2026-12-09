// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Drawing.Drawing2D;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Preferences;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Onboarding;

/// <summary>The welcome: four short pages in a window of their own. What the app does with the key already heard, where to find its icon, the
/// shortcuts with the one to try, and the two choices that change what a person sees. Shown on the first run and whenever Settings asks
/// for it; never on its own again. Page 1 shows the key being heard, live (<see cref="WelcomeHero"/>), on a frame clock of its own that runs
/// only while this window is on that page, on screen and may move (<see cref="WantsMotion"/>); every other page is still, and changes only
/// when a reading arrives (<see cref="ShowHeard"/>), when the panel shows (<see cref="NotePanelShown"/>) or when the person acts. A choice
/// applies at once, as in <see cref="SettingsWindow"/>, and is reported the same way: a function from the latest settings to the new ones.
/// Built in logical units with the layout suspended and scaled once, then fitted in device pixels; one fixed size, that of the tallest
/// page.</summary>
internal sealed partial class WelcomeWindow : Form
{
    // Wide enough for the key tile and its words with the notes under them; the tallest page, title bar included, stays within 560 logical
    // pixels, which a test holds.
    private const int LogicalWidth = 560;

    private const int Gutter = 24;
    private const int TopPadding = 8;
    private const int BottomPadding = 16;
    private const int ContentWidth = LogicalWidth - (2 * Gutter);

    private readonly Func<bool> openTaskbarSettings;
    private readonly List<Font> fonts = [];
    private readonly List<Label> mutedLabels = [];
    private readonly List<LinkLabel> links = [];
    private readonly List<Stage> stages = [];
    private readonly Icon? appIcon = AppIcon.Load();
    private readonly IDisposable themeSubscription;
    private readonly Font bold;
    private readonly Font caption;
    private readonly Font headline;
    private readonly WelcomeHero hero;
    private readonly Func<bool> readsWindowsAnimation;
    private readonly Func<UiLanguage> readsWindowsLanguage;      // the language Windows' display language gives: a test says which
    private readonly Panel backHost = new();
    private readonly IconButton backButton = new("");
    private readonly Panel pageArea = new();
    private readonly TableLayoutPanel footer = new();
    private readonly PageDots dots = new();
    private readonly FluentButton nextButton = new();
    private readonly FluentButton closeButton = new();
    private PageGroup[] pages = [];

    private WelcomeFacts facts;
    private WelcomeContent content;
    private TraySettings settings;
    private KeyEstimate? heardKey;
    private bool panelShown;
    private bool syncing;
    private bool built;
    private bool windowsAnimates;      // what Windows said last, read again when the theme changes
    private bool wantedMotion;
    private readonly List<Action> textBindings = [];
    private int pageIndex;
    private ThemePalette palette = WindowsTheme.Palette;
    private (MusicalKey? Key, bool? Settled, KeyNotationStyle Notation, Accidentals Accidentals, ThemePalette Palette, int Dpi)? drawn;

    /// <summary>A test gives the frame clock a time it steps by hand (and then no thread ticks), says whether Windows' <i>Animation effects</i>
    /// are on, since a build machine's session may have them off, and says which language Windows' display language gives.</summary>
    public WelcomeWindow(WelcomeFacts facts, TraySettings settings, bool startWithWindows, Func<bool>? openTaskbarSettings = null,
        TimeProvider? time = null, Func<bool>? windowsAnimation = null, Func<UiLanguage>? windowsLanguage = null)
    {
        this.facts = facts;
        this.settings = settings;
        this.openTaskbarSettings = openTaskbarSettings ?? ShellLauncher.TryOpenTaskbarSettings;
        readsWindowsAnimation = windowsAnimation ?? MotionPreference.WindowsAnimates;
        windowsAnimates = readsWindowsAnimation();
        readsWindowsLanguage = windowsLanguage ?? (() => UiLanguage.Resolve(chosen: null, WindowsLanguages.Read()));
        content = WelcomeContent.For(facts);
        hero = new WelcomeHero(this, StageContentWidth, time);
        hero.Apply(facts, settings);

        Font = Own(Typeface.Of(Typeface.Body));
        bold = Own(Typeface.Of(Typeface.Body, FontStyle.Bold));
        caption = Own(Typeface.Of(Typeface.Caption));
        headline = Own(Typeface.Strong(Typeface.Title));      // Windows' title: semibold, the largest words on a page

        SuspendLayout();
        Bind(() =>
        {
            Text = WelcomeContent.Title;
            AccessibleName = Text;
        });
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;      // a tray app whose icon may be hidden needs one thing that cannot be lost
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Padding = new Padding(Gutter, TopPadding, Gutter, BottomPadding);

        BuildFrame();
        ResumeLayout(performLayout: false);

        // Everything above is in logical units; scale it once, so the size fitted below is in device pixels and is not scaled a second time.
        PerformAutoScale();

        PopulateChoices(settings, startWithWindows);
        Wire();
        ApplyTheme();
        themeSubscription = WindowsTheme.Follow(this, ApplyTheme);
        GoTo(0);
        FitToContent();
        built = true;
    }

    /// <summary>Sets a control's words now and again whenever <see cref="ApplyText"/> runs: each of the window's texts is registered here
    /// as how to set it.</summary>
    private void Bind(Action set)
    {
        textBindings.Add(set);
        set();
    }

    /// <summary>Every word the window has, in the language the app speaks now. The constructor builds the window with it and a change of language
    /// calls it again, then the window is laid out again, since the same words may need more room.</summary>
    public void ApplyText()
    {
        content = WelcomeContent.For(facts);
        for (int index = 0; index < pages.Length; index++)
        {
            pages[index].ApplyHeadline(content.Headlines[index]);
        }

        foreach (Action set in textBindings)
        {
            set();
        }

        FillShortcuts();
        FillChoices();
        dots.ApplyText();
        if (taskbarProblem.Text.Length > 0)
        {
            taskbarProblem.Text = WelcomeContent.TaskbarSettingsRefused;
        }

        hero.ApplyText();
        FitToContent();
    }

    /// <summary>A choice was made on page 4. The function turns the latest settings into the new ones.</summary>
    public event EventHandler<Func<TraySettings, TraySettings>>? Changed;

    public event EventHandler<bool>? StartWithWindowsChanged;

    public event EventHandler? SettingsRequested;

    internal int PageIndex => pageIndex;

    internal Control CurrentPage => pages[pageIndex];

    /// <summary>Page 1's animation clock, which runs only while <see cref="WantsMotion"/> and something moves. Internal for the tests.</summary>
    internal FrameClock Clock => hero.Clock;

    internal WelcomeHero Hero => hero;

    /// <summary>Whether anything on this window may move, and so whether the app should follow the music for it: it is on screen and not
    /// minimised, on page 1 (the only page with anything live), and both the person's <i>Animate</i> setting and Windows' <i>Animation effects</i>
    /// allow motion. A welcome that is closed, or on another page, asks the app for nothing.</summary>
    internal bool WantsMotion =>
        built && !IsDisposed && Visible && WindowState != FormWindowState.Minimized && pageIndex == IntroPage && settings.AnimatePanel
        && windowsAnimates;

    /// <summary>What <see cref="WantsMotion"/> says has changed: the app starts or stops following the music for this window.</summary>
    internal event EventHandler? WantsMotionChanged;

    /// <summary>The notes of the last three seconds, five times a second, or none, for page 1's notes view. Taken only while
    /// <see cref="WantsMotion"/>.</summary>
    public void ShowLiveNotes(PitchProfile? live) => hero.ShowLiveNotes(live);

    /// <summary>The pulse page 1's tile follows, or <c>null</c> for none. The app gives one only while <see cref="WantsMotion"/>.</summary>
    public void UsePulse(LivePulse? pulse) => hero.UsePulse(pulse);

    /// <summary>How long the light on page 1 is held back now.</summary>
    internal TimeSpan LightDelay => hero.LightDelay;

    /// <summary>How long the light on page 1 is held back, as the tray works it out now.</summary>
    public void UseLightDelay(int milliseconds) => hero.UseLightDelay(milliseconds);

    /// <summary>Takes what is set now, for when the tray menu or Settings changed something this window shows while it was open; raises
    /// nothing but <see cref="WantsMotionChanged"/>. A shortcut set or removed rewrites page 3's words.</summary>
    public void SyncFrom(WelcomeFacts latest, TraySettings latestSettings, bool startWithWindows)
    {
        settings = latestSettings;
        PopulateChoices(latestSettings, startWithWindows);
        if (latest != facts)
        {
            facts = latest;
            content = WelcomeContent.For(latest);
            FillShortcuts();
            FitToContent();
        }

        RenderHeard();
        MotionMayHaveChanged();
    }

    /// <summary>Shows what the tray's icon shows: the key and tempo of the reading, or the idle tile while nothing plays. A reading that
    /// says nothing plays shows nothing, so a held key does not look live.</summary>
    public void ShowHeard(ListeningReading? reading)
    {
        heardKey = reading is { State: ListeningState.Listening or ListeningState.Quiet } ? reading.Key : null;
        hero.Show(reading);
        RenderPictures();
    }

    /// <summary>The panel was shown while this window is open, however it was opened: page 3's "try it" has worked. Said once, and kept; a
    /// screen reader hears it if page 3 is shown.</summary>
    public void NotePanelShown()
    {
        if (panelShown)
        {
            return;
        }

        panelShown = true;
        triedIt.Text = content.TriedIt;
        if (pageIndex == ShortcutsPage)
        {
            Announce(triedIt, content.TriedIt);
        }
    }

    internal void GoTo(int page)
    {
        pageIndex = Math.Clamp(page, 0, pages.Length - 1);
        for (int index = 0; index < pages.Length; index++)
        {
            pages[index].Visible = index == pageIndex;
        }

        bool last = pageIndex == pages.Length - 1;
        backButton.Visible = pageIndex > 0;
        languageGroup.Visible = pageIndex == IntroPage;
        nextButton.Visible = !last;
        AcceptButton = last ? closeButton : nextButton;
        dots.Current = pageIndex;
        if (Visible)
        {
            pages[pageIndex].Focus();
        }

        MotionMayHaveChanged();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        pages[pageIndex].Focus();
    }

    /// <summary>The window is shown, hidden, closed or minimised: page 1's motion may start or stop. (A form hidden or minimised does not
    /// reliably tell its children, so the hero is told here.)</summary>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        MotionMayHaveChanged();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        MotionMayHaveChanged();
    }

    private void MotionMayHaveChanged()
    {
        bool now = WantsMotion;
        if (now == wantedMotion)
        {
            return;
        }

        wantedMotion = now;
        hero.Run(now);
        WantsMotionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Wire()
    {
        backButton.Click += (_, _) => GoTo(pageIndex - 1);
        nextButton.Click += (_, _) => GoTo(pageIndex + 1);
        closeButton.Click += (_, _) => Close();
    }

    /// <summary>The window is a fixed width and as tall as its tallest page: the form's own AutoSize does not take a width from a docked
    /// grid.</summary>
    private void FitToContent()
    {
        FitShortcutColumns();
        int width = LogicalToDeviceUnits(LogicalWidth);
        var inner = new Size(width - Padding.Horizontal, 0);
        int tallest = pages.Max(page => page.Content.GetPreferredSize(inner).Height);
        ClientSize = new Size(width, backHost.Height + tallest + footer.GetPreferredSize(inner).Height + footer.Margin.Vertical + Padding.Vertical);
    }

    /// <summary>The window's DPI changed. WinForms scales the form, its layout and the fonts set on its controls, but not the form's own
    /// padding, the key's two fonts the hero swaps between, nor the fonts the notes keep for their own painting: those follow here, and the
    /// window fits its pages again at the new scale.</summary>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        FollowDpi(DpiFonts.Factor(e.DeviceDpiOld, e.DeviceDpiNew));
    }

    /// <summary>What a change of DPI does to the window besides what WinForms does, in one step. For the tests, which cannot make Windows
    /// change a window's DPI.</summary>
    internal void FollowDpi(float factor)
    {
        Padding = new Padding(
            LogicalToDeviceUnits(Gutter), LogicalToDeviceUnits(TopPadding), LogicalToDeviceUnits(Gutter), LogicalToDeviceUnits(BottomPadding));
        hero.FollowFonts(factor);
        ScaleOwnedFonts(this, factor);
        FitToContent();
        RenderPictures();
    }

    private static void ScaleOwnedFonts(Control parent, float factor)
    {
        foreach (Control child in parent.Controls)
        {
            (child as IOwnsDpiFonts)?.ScaleFonts(factor);
            ScaleOwnedFonts(child, factor);
        }
    }

    private void ApplyTheme()
    {
        palette = WindowsTheme.Palette;
        windowsAnimates = readsWindowsAnimation();      // this runs when Windows' Accessibility settings change, Animation effects among them
        // The window stands on the base, what each page shows on a raised card, and the foot on a band of the card's colour (FooterBand).
        BackColor = palette.Base;
        ForeColor = palette.Text;
        pageArea.BackColor = palette.Base;
        footer.BackColor = palette.Card;
        foreach (Stage stage in stages)
        {
            stage.Palette = palette;
        }

        foreach (Label label in mutedLabels)
        {
            label.ForeColor = palette.MutedText;
        }

        foreach (LinkLabel label in links)
        {
            label.LinkColor = label.ActiveLinkColor = label.VisitedLinkColor = palette.Link;
        }

        taskbarProblem.ForeColor = palette.Problem;
        backButton.Palette = palette with { Surface = palette.Base };      // it paints its surface behind the arrow, and stands on the base
        languageBox.Palette = notationBox.Palette = palette;
        choicesCard.Palette = palette;
        startupToggle.Palette = palette;
        foreach (FluentButton button in new[] { closeButton, nextButton, openTaskbarButton })
        {
            button.Palette = palette;
        }

        dots.Palette = palette;
        hero.UsePalette(palette);
        if (IsHandleCreated)
        {
            DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
        }

        RenderPictures();
        MotionMayHaveChanged();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Invalidate();       // the foot's band follows the foot
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        Rectangle band = FooterBand();
        using var fill = new SolidBrush(palette.Card);
        using var line = new SolidBrush(palette.CardStroke);
        e.Graphics.FillRectangle(fill, band);
        e.Graphics.FillRectangle(line, band.X, band.Y, band.Width, Card.StrokeAt(DeviceDpi));
    }

    /// <summary>The band under the foot, edge to edge and down to the bottom, starting a gutter above the dots and buttons: Windows 11's
    /// command area, which parts the way on from what the page says.</summary>
    private Rectangle FooterBand()
    {
        int top = PointToClient(footer.PointToScreen(Point.Empty)).Y - LogicalToDeviceUnits(Spacing.L);
        return new Rectangle(0, top, ClientSize.Width, Math.Max(0, ClientSize.Height - top));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
    }

    protected override void SetVisibleCore(bool value) => Reveal.SetVisible(this, value, base.SetVisibleCore);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            built = false;          // the window going away says nothing more about motion
            wantedMotion = false;
            themeSubscription.Dispose();
            hero.Dispose();
            sketch.Image?.Dispose();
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

    private static void Announce(Control control, string text) =>
        control.AccessibilityObject?.RaiseAutomationNotification(
            System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
            System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent,
            text);

    /// <summary>A raised surface behind what a page is about (page 1's key, page 2's sketch, page 3's shortcuts): the card's colour, a hairline and
    /// the card's corners, on the window's ground, as Settings' cards are. A fixed width; as tall as what it holds.</summary>
    private sealed class Stage : TableLayoutPanel
    {
        private ThemePalette palette = WindowsTheme.Of(dark: false);

        public Stage(int logicalWidth, Padding inset)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ColumnCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            MinimumSize = MaximumSize = new Size(logicalWidth, 0);
            Padding = inset;
            BackColor = palette.Card;
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public ThemePalette Palette
        {
            get => palette;
            set
            {
                palette = value;
                BackColor = value.Card;
                Invalidate(invalidateChildren: true);
            }
        }

        public void Add(Control control, Padding margin)
        {
            control.Margin = margin;
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(control, 0, RowCount++);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(Ground());
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            float stroke = Card.StrokeAt(DeviceDpi);
            var bounds = new RectangleF(stroke / 2, stroke / 2, Width - stroke, Height - stroke);
            using GraphicsPath path = Shapes.RoundedRectangle(bounds, LogicalUnits.ToDevice((float)Radius.Card, DeviceDpi));
            using var brush = new SolidBrush(palette.Card);
            using var pen = new Pen(palette.CardStroke, stroke);
            graphics.FillPath(brush, path);
            graphics.DrawPath(pen, path);
        }

        private Color Ground()
        {
            for (Control? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
            {
                if (ancestor.BackColor.A == 255)
                {
                    return ancestor.BackColor;
                }
            }

            return palette.Base;
        }
    }

    /// <summary>A page: a group a screen reader names with its number and headline, and reads when focus lands on it.</summary>
    private sealed class PageGroup : Panel
    {
        public PageGroup(int index, string headline, Font headlineFont)
        {
            // A panel takes focus only if told it may; it is never a stop on the Tab key, only where focus goes when the page changes.
            SetStyle(ControlStyles.Selectable, true);
            TabStop = false;
            Dock = DockStyle.Fill;
            AccessibleRole = AccessibleRole.Grouping;
            this.index = index;
            ApplyHeadline(headline);
            Content = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Margin = Padding.Empty,
            };
            Content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Content.Controls.Add(headlineLabel = new Label
            {
                Text = headline,
                AutoSize = true,
                Font = headlineFont,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, Spacing.L)
            }, 0, Content.RowCount++);
            Controls.Add(Content);
        }

        private readonly int index;
        private readonly Label headlineLabel;

        public void ApplyHeadline(string headline)
        {
            AccessibleName = Words.Format(Strings.Welcome_PageName, index + 1, WelcomeContent.PageCount, headline);
            if (headlineLabel is not null)
            {
                headlineLabel.Text = headline;
            }
        }

        public TableLayoutPanel Content { get; }
    }
}

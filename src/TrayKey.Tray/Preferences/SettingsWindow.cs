// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Preferences;

/// <summary>The settings, in a window the way Windows 11's own Settings is: cards of rows under section headers (General, Panel, Shortcuts, About), a
/// footer with the version and the one button, Close, and a thin scroll bar when the cards are taller than the screen allows. A change
/// takes effect at once, so there is nothing to confirm. A change is reported as a function that turns the latest settings into the new
/// ones, not as a whole new set: the tray menu can change a setting while this window is open, and a stale copy must not undo it. A hotkey
/// is tried against Windows before it is kept: one another program already holds is refused, with the reason, and the field goes back to
/// what it had.</summary>
internal sealed partial class SettingsWindow : Form
{
    private const int LogicalWidth = 600;
    private const int LogicalMaximumHeight = 720;
    private const int LogicalScreenMargin = 32;
    private const int LogicalFooterHeight = 56;
    private const int LogicalWideBox = 296;

    /// <summary>The value of the Light delay box's first entry, which is no number of milliseconds.</summary>
    private const int AutomaticDelay = -1;

    /// <summary>What the line under the hotkeys is saying, which is also what colours it.</summary>
    private enum HotkeyLine
    {
        Rest,

        Recording,

        /// <summary>What was done, or that it could not be: the outcome of the last press.</summary>
        Outcome,

        /// <summary>Why a shortcut was refused, or that the notices could not be opened: red.</summary>
        Problem,
    }

    private readonly Func<HotkeyAction, Hotkey?, string?> tryHotkey;
    private readonly List<Font> fonts = [];
    private readonly ChoiceBox languageBox = new();
    private readonly ChoiceBox notationBox = new();
    private readonly ChoiceBox accidentalsBox = new();
    private readonly ChoiceBox rangeBox = new();
    private readonly ChoiceBox lightBox = new();
    private readonly ChoiceBox delayBox = new();
    private readonly Func<bool> readsWindowsAnimation;      // Windows' Animation effects: a test says what they are
    private readonly Func<UiLanguage> readsWindowsLanguage;      // the language Windows' display language gives: a test says which
    private readonly ToggleSwitch certaintyToggle = new();
    private readonly ToggleSwitch notesToggle = new();
    private readonly ToggleSwitch motionToggle = new();
    private readonly ToggleSwitch panelOnStartToggle = new();
    private readonly ToggleSwitch startupToggle = new();
    private readonly ToggleSwitch updatesToggle = new();
    private readonly bool offersUpdates;      // the update component is installed: only then is there a row for it
    private readonly HotkeyField panelHotkeyBox = new();
    private readonly HotkeyField copyHotkeyBox = new();
    private readonly Label hotkeyMessage = new();
    private HotkeyLine hotkeyLine = HotkeyLine.Rest;
    private readonly LinkLabel noticesLink = new();
    private readonly Icon? appIcon = AppIcon.Load();
    private readonly List<Label> headers = [];
    private readonly List<Card> cards = [];
    private readonly SectionStack content = new();
    private readonly ScrollViewport viewport;
    private readonly Panel footer = new();
    private readonly FluentButton closeButton = new() { Kind = FluentButtonKind.Accent, MinimumLogicalWidth = 96 };
    private readonly FluentButton welcomeButton = new() { MinimumLogicalWidth = 96 };
    private readonly FluentButton restoreButton = new() { MinimumLogicalWidth = 96 };
    private readonly FluentButton uninstallButton = new() { MinimumLogicalWidth = 96 };
    private readonly string? uninstallerPath = Uninstaller.Find(AppContext.BaseDirectory);      // only an installed copy has one
    private readonly IDisposable themeSubscription;
    private ThemePalette palette = WindowsTheme.Palette;      // read when the theme changes, not on every paint: it reads the registry
    private Hotkey? panelHotkey;
    private Hotkey? copyHotkey;
    private bool syncing;
    private Rectangle? workingArea;
    private readonly List<Action> textBindings = [];

    public SettingsWindow(
        TraySettings settings,
        bool startWithWindows,
        Func<HotkeyAction, Hotkey?, string?> tryHotkey,
        string? panelHotkeyProblem = null,
        Func<bool>? windowsAnimation = null,
        Func<UiLanguage>? windowsLanguage = null,
        bool offersUpdates = false,
        Func<AudioSource, IReadOnlyList<AudioDevice>>? listDevices = null)
    {
        this.tryHotkey = tryHotkey;
        this.listDevices = listDevices ?? (_ => []);
        this.offersUpdates = offersUpdates;
        readsWindowsAnimation = windowsAnimation ?? MotionPreference.WindowsAnimates;
        readsWindowsLanguage = windowsLanguage ?? (() => UiLanguage.Resolve(chosen: null, WindowsLanguages.Read()));
        Font = Own(Typeface.Of(Typeface.Body));
        Font strong = Own(Typeface.BodyStrong());
        Font caption = Own(Typeface.Of(Typeface.Caption));

        SuspendLayout();
        Bind(() =>
        {
            Text = Words.Format(Strings.Settings_WindowTitle, DisplayText.AppName);
            AccessibleName = Text;
        });
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);

        // The two boxes with long entries ("Predeterminado de Windows (Español)") are wider than the rest, so what is chosen is not cut short.
        languageBox.Width = notationBox.Width = accidentalsBox.Width = outputBox.Width = inputBox.Width = LogicalWideBox;

        // General first: the language is what a person who cannot read the rest looks for.
        Card general = AddSection(() => Strings.Settings_SectionGeneral, strong);
        AddRow(general, languageBox, () => Strings.Settings_Language, () => Strings.Settings_LanguageNote);
        FillChoices();
        AddRow(general, notationBox, () => Strings.Settings_KeyNotation, () => Strings.Settings_NotationNote);
        AddRow(general, accidentalsBox, () => Strings.Settings_Accidentals, () => Strings.Settings_AccidentalsNote);
        AddRow(general, rangeBox, () => Strings.Settings_BpmRange, () => Strings.Settings_BpmRangeNote);
        AddRow(general, startupToggle, () => Strings.Settings_StartWithWindows);
        if (offersUpdates)
        {
            AddRow(general, updatesToggle, () => Strings.Settings_CheckForUpdates, () => Strings.Settings_CheckForUpdatesNote);
        }

        AddSoundCard(strong);

        Card panel = AddSection(() => Strings.Settings_Panel, strong);
        AddRow(panel, certaintyToggle, () => Strings.Settings_ShowCertainty);
        AddRow(panel, notesToggle, () => Strings.Settings_ShowNotes, () => Strings.Settings_ShowNotesNote);
        AddRow(panel, motionToggle, () => Strings.Settings_Animate, () => Strings.Settings_AnimateNote);
        AddRow(panel, lightBox, () => Strings.Settings_LightFollows);
        AddRow(panel, delayBox, () => Strings.Settings_LightDelay,
            () => Words.Format(Strings.Settings_LightDelayNote, LightDelays.AutomaticBluetoothMilliseconds));
        AddRow(panel, panelOnStartToggle, () => Strings.Settings_ShowPanelOnStart);

        Card shortcuts = AddSection(() => Strings.Settings_SectionShortcuts, strong);
        AddHotkeyRow(shortcuts, panelHotkeyBox, HotkeyAction.TogglePanel);
        AddHotkeyRow(shortcuts, copyHotkeyBox, HotkeyAction.CopyKeyAndBpm);
        // One line under the shortcuts: how to set one, or, in red, why one was refused. Room for two lines is kept either way, so the window does
        // not jump when a message appears.
        hotkeyMessage.Font = caption;
        hotkeyMessage.AccessibleRole = AccessibleRole.Alert;
        hotkeyMessage.Text = SettingsHotkeyText.Rest;
        shortcuts.Controls.Add(new CardMessage(hotkeyMessage));

        // The way back to the welcome, in a card of its own at the end.
        Card about = AddSection(() => Strings.Settings_SectionAbout, strong);
        AddRow(about, welcomeButton, () => Strings.Settings_AboutWelcome);
        Bind(() =>
        {
            welcomeButton.Text = Strings.Settings_ShowWelcome;
            welcomeButton.AccessibleName = Strings.Settings_ShowWelcomeName;
        });
        welcomeButton.Click += (_, _) => WelcomeRequested?.Invoke(this, EventArgs.Empty);

        AddRow(about, restoreButton, () => Strings.Settings_RestoreRow, () => Strings.Settings_RestoreNote);
        Bind(() =>
        {
            restoreButton.Text = Strings.Settings_RestoreButton;
            restoreButton.AccessibleName = Strings.Settings_RestoreButtonName;
        });
        restoreButton.Click += (_, _) => RestoreDefaults();

        if (uninstallerPath is not null)
        {
            AddRow(about, uninstallButton, () => Strings.Settings_UninstallRow, () => Strings.Settings_UninstallNote);
            Bind(() =>
            {
                uninstallButton.Text = Strings.Settings_UninstallButton;
                uninstallButton.AccessibleName = Strings.Settings_UninstallButtonName;
            });
            uninstallButton.Click += (_, _) => Uninstall();
        }

        viewport = new ScrollViewport(content) { TabStop = false };
        Controls.Add(viewport);

        // The foot, outside what scrolls: which version this is, and whose work it stands on, beside the one button.
        bool hasNotices = File.Exists(NoticesPath);
        Bind(() => ApplyNoticesLink(hasNotices));
        noticesLink.AutoSize = true;
        noticesLink.Font = caption;
        noticesLink.UseMnemonic = false;
        noticesLink.LinkBehavior = LinkBehavior.HoverUnderline;
        noticesLink.LinkClicked += (_, _) => OpenNotices();
        Bind(() => closeButton.Text = Strings.Settings_Close);
        // No DialogResult: it closes only a form shown with ShowDialog, and this one is modeless on purpose (a change applies at
        // once, like Windows 11 Settings), so the button closes it itself. Enter and Esc press it too (Accept and Cancel).
        closeButton.Click += (_, _) => Close();
        footer.Controls.Add(noticesLink);
        footer.Controls.Add(closeButton);
        footer.Paint += (_, e) => PaintFooterEdge(e.Graphics);
        Controls.Add(footer);
        AcceptButton = closeButton;
        CancelButton = closeButton;
        ResumeLayout(performLayout: false);

        // Everything above is in logical units; scale it once, so the size fitted below is in device pixels and is
        // not scaled a second time (the same rule as the panel's).
        PerformAutoScale();

        PopulateFrom(settings, startWithWindows);
        Wire();
        ApplyTheme();
        themeSubscription = WindowsTheme.Follow(this, () =>
        {
            ApplyTheme();
            UpdateLightEnabled();      // Windows' Animation effects change with the same event: the light's rows follow it
        });
        FitToContent();

        if (panelHotkeyProblem is not null)
        {
            ShowHotkeyLine(HotkeyLine.Problem, panelHotkeyProblem, announce: false);
        }
    }

    private static string NoticesPath => Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

    private void OpenNotices()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(NoticesPath) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException)
        {
            ShowHotkeyLine(HotkeyLine.Problem, Words.Format(Strings.Settings_NoticesOpenFailed, NoticesPath));
        }
    }

    /// <summary>The screen's working area the window must fit in: the real one, unless a test says otherwise. Settings grows with every
    /// add-on, and a 1366 by 768 screen has 720 px to give it.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle WorkingArea
    {
        get => workingArea ?? Screen.FromControl(this).WorkingArea;
        set => workingArea = value;
    }

    /// <summary>Whether the cards are taller than the window has room for, so that a scroll bar is in use.</summary>
    internal bool Scrolls => viewport.Scrolls;

    /// <summary>What scrolls: for the tests and the snapshot tool.</summary>
    internal ScrollViewport Viewport => viewport;

    /// <summary>The foot, outside what scrolls.</summary>
    internal Control Footer => footer;

    /// <summary>Scrolls to the last card: for the snapshot tool.</summary>
    internal void ScrollToEnd() => viewport.Offset = int.MaxValue;

    /// <summary>
    /// The window is 600 logical pixels wide and as tall as its cards and its foot, but never taller than the screen's working area less 32
    /// logical pixels, nor than 720: past that it keeps that height and the cards scroll under the foot, which stays. The scroll bar lives in a
    /// gutter that is always reserved, so nothing moves when it appears. The form's own AutoSize does not take a size from a viewport.
    /// </summary>
    internal void FitToContent()
    {
        int width = LogicalToDeviceUnits(LogicalWidth);
        int footerHeight = LayOutFooter(width);
        int contentHeight = content.GetPreferredSize(new Size(ScrollViewport.ContentWidthAt(width, DeviceDpi), 0)).Height;

        // The room is what the working area and the cap leave under the title bar and borders. The frame is asked of the form, not read off a size
        // just set: Windows holds a window to the screen's size (a 1024 by 768 runner), and a height set past that comes back smaller than
        // it was asked.
        Rectangle area = WorkingArea;
        int frame = SizeFromClientSize(Size.Empty).Height;
        int outerMaximum = Math.Min(area.Height - LogicalToDeviceUnits(LogicalScreenMargin), LogicalToDeviceUnits(LogicalMaximumHeight));
        int clientMaximum = Math.Max(footerHeight, outerMaximum - frame);
        int clientHeight = Math.Min(contentHeight + footerHeight, clientMaximum);
        bool scrolls = contentHeight > clientHeight - footerHeight;

        ClientSize = new Size(width, clientHeight);
        viewport.SetBounds(0, 0, width, clientHeight - footerHeight);
        footer.SetBounds(0, clientHeight - footerHeight, width, footerHeight);
        content.Width = ScrollViewport.ContentWidthAt(width, DeviceDpi);
        viewport.Refit();
        if (scrolls && IsHandleCreated && Visible && area.IntersectsWith(Bounds))
        {
            Location = PanelPlacement.Keep(Bounds, Size, area);
        }
    }

    /// <summary>Places the foot's two parts for a window <paramref name="width"/> wide and says how tall the foot is: 56 logical pixels, or more
    /// if the version line wraps in the room the button leaves it.</summary>
    private int LayOutFooter(int width)
    {
        int pad = LogicalToDeviceUnits(Spacing.Xl);
        Size button = closeButton.GetPreferredSize(Size.Empty);
        int room = width - (2 * pad) - button.Width - LogicalToDeviceUnits(Spacing.L);
        noticesLink.MaximumSize = new Size(Math.Max(1, room), 0);
        Size link = noticesLink.GetPreferredSize(noticesLink.MaximumSize);
        int needed = Math.Max(link.Height, button.Height) + (2 * LogicalToDeviceUnits(Spacing.M));
        int height = Math.Max(LogicalToDeviceUnits(LogicalFooterHeight), needed);
        noticesLink.SetBounds(pad, (height - link.Height) / 2, link.Width, link.Height);
        closeButton.SetBounds(width - pad - button.Width, (height - button.Height) / 2, button.Width, button.Height);
        return height;
    }

    /// <summary>The foot's line along its top, in the card outline's colour.</summary>
    private void PaintFooterEdge(Graphics graphics)
    {
        using var brush = new SolidBrush(palette.CardStroke);
        graphics.FillRectangle(brush, 0, 0, footer.Width, Card.StrokeAt(DeviceDpi));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        FitToContent();
    }

    /// <summary>CenterScreen chooses the screen as the window is shown, which need not be the one the constructor measured.</summary>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        FitToContent();
    }

    public event EventHandler<Func<TraySettings, TraySettings>>? Changed;

    public event EventHandler<bool>? StartWithWindowsChanged;

    public event EventHandler? WelcomeRequested;

    /// <summary>Takes the settings as they are now, for when something else changed one while the window was open. Raises nothing.</summary>
    public void SyncFrom(TraySettings settings, bool startWithWindows) => PopulateFrom(settings, startWithWindows);

    private void PopulateFrom(TraySettings settings, bool startWithWindows)
    {
        syncing = true;
        try
        {
            SelectLanguage(settings.Language);
            SelectNotation(settings.Notation);
            SelectChoice(accidentalsBox, settings.Accidentals);
            SelectChoice(rangeBox, settings.BpmRange);
            certaintyToggle.Checked = settings.ShowCertainty;
            notesToggle.Checked = settings.ShowNotes;
            motionToggle.Checked = settings.AnimatePanel;
            SelectChoice(lightBox, settings.LightFollows);
            SelectChoice(delayBox, settings.AutomaticLightDelay ? AutomaticDelay : settings.LightDelayMilliseconds);
            SelectDevices(settings);
            UpdateLightEnabled();
            panelOnStartToggle.Checked = settings.ShowPanelOnStart;
            startupToggle.Checked = startWithWindows;
            updatesToggle.Checked = settings.CheckForUpdates;
            panelHotkey = settings.PanelHotkey;
            copyHotkey = settings.CopyHotkey;
            panelHotkeyBox.Value = panelHotkey;
            copyHotkeyBox.Value = copyHotkey;
        }
        finally
        {
            syncing = false;
        }
    }

    private void Wire()
    {
        languageBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && languageBox.SelectedItem is LanguageChoice choice)
            {
                Raise(settings => settings with { Language = choice.Tag });
            }
        };

        notationBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && notationBox.SelectedItem is NotationChoice choice)
            {
                Raise(settings => settings with { Notation = choice.Style });
            }
        };

        accidentalsBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && accidentalsBox.SelectedItem is Choice<Accidentals> choice)
            {
                Raise(settings => settings with { Accidentals = choice.Value });
            }
        };

        rangeBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && rangeBox.SelectedItem is Choice<BpmRange> choice)
            {
                Raise(settings => settings with { BpmRange = choice.Value });
            }
        };

        WireDeviceBoxes();
        certaintyToggle.CheckedChanged += (_, _) => RaiseIfPressed(settings => settings with { ShowCertainty = certaintyToggle.Checked });
        notesToggle.CheckedChanged += (_, _) => RaiseIfPressed(settings => settings with { ShowNotes = notesToggle.Checked });
        motionToggle.CheckedChanged += (_, _) =>
        {
            UpdateLightEnabled();
            RaiseIfPressed(settings => settings with { AnimatePanel = motionToggle.Checked });
        };
        lightBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && lightBox.SelectedItem is Choice<LightFollows> choice)
            {
                Raise(settings => settings with { LightFollows = choice.Value });
            }
        };

        delayBox.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && delayBox.SelectedItem is Choice<int> choice)
            {
                Raise(settings => choice.Value == AutomaticDelay
                    ? settings with { AutomaticLightDelay = true }
                    : settings with { AutomaticLightDelay = false, LightDelayMilliseconds = choice.Value });
            }
        };

        panelOnStartToggle.CheckedChanged += (_, _) => RaiseIfPressed(settings => settings with { ShowPanelOnStart = panelOnStartToggle.Checked });
        startupToggle.CheckedChanged += (_, _) =>
        {
            if (!syncing)
            {
                StartWithWindowsChanged?.Invoke(this, startupToggle.Checked);
            }
        };

        updatesToggle.CheckedChanged += (_, _) => RaiseIfPressed(settings => settings with { CheckForUpdates = updatesToggle.Checked });
        panelHotkeyBox.ValueChanged += (_, _) => HotkeyPressed(panelHotkeyBox, HotkeyAction.TogglePanel);
        copyHotkeyBox.ValueChanged += (_, _) => HotkeyPressed(copyHotkeyBox, HotkeyAction.CopyKeyAndBpm);
        panelHotkeyBox.Rejected += (_, why) => ShowHotkeyLine(HotkeyLine.Problem, why);
        copyHotkeyBox.Rejected += (_, why) => ShowHotkeyLine(HotkeyLine.Problem, why);
        panelHotkeyBox.RecordingChanged += (_, _) => HotkeyFocusChanged(panelHotkeyBox);
        copyHotkeyBox.RecordingChanged += (_, _) => HotkeyFocusChanged(copyHotkeyBox);
    }

    private void HotkeyPressed(HotkeyField field, HotkeyAction action)
    {
        Hotkey? wanted = field.Value;
        string? problem = tryHotkey(action, wanted);
        if (problem is not null)
        {
            field.Value = action == HotkeyAction.TogglePanel ? panelHotkey : copyHotkey;
            ShowHotkeyLine(HotkeyLine.Problem, problem);
            return;
        }

        ShowHotkeyLine(HotkeyLine.Outcome, wanted is { } kept ? SettingsHotkeyText.Saved(kept, action) : SettingsHotkeyText.Removed(action));
        if (action == HotkeyAction.TogglePanel)
        {
            panelHotkey = wanted;
            Raise(settings => settings with { PanelHotkey = wanted });
        }
        else
        {
            copyHotkey = wanted;
            Raise(settings => settings with { CopyHotkey = wanted });
        }
    }

    /// <summary>A field took or lost focus: while one waits, the line says what to press; when it lets go the line goes back to how to
    /// start, unless a refusal is showing, which stays until the next thing the person does.</summary>
    private void HotkeyFocusChanged(HotkeyField field)
    {
        if (field.Recording)
        {
            ShowHotkeyLine(HotkeyLine.Recording, SettingsHotkeyText.Recording, announce: false);
        }
        else if (hotkeyLine != HotkeyLine.Problem)
        {
            ShowHotkeyLine(HotkeyLine.Rest, SettingsHotkeyText.Rest, announce: false);
        }
    }

    /// <summary>Says something on the line under the shortcuts, coloured for what it is, and lets a screen reader hear an outcome or a
    /// refusal without the person moving focus; the window refits if a long message needs more than the two lines kept for it.</summary>
    private void ShowHotkeyLine(HotkeyLine line, string text, bool announce = true)
    {
        hotkeyLine = line;
        hotkeyMessage.Text = text;
        PaintHotkeyMessage(palette);
        FitToContent();
        if (announce)
        {
            hotkeyMessage.AccessibilityObject?.RaiseAutomationNotification(
                System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
                System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent,
                text);
        }
    }

    /// <summary>A warning the person must be able to read, in the theme's own terms: red enough to look like one. How to start is muted;
    /// the rest is plain text.</summary>
    private void PaintHotkeyMessage(ThemePalette palette) =>
        hotkeyMessage.ForeColor = hotkeyLine switch
        {
            HotkeyLine.Problem => palette.Problem,
            HotkeyLine.Rest => palette.MutedText,
            _ => palette.Text,
        };

    private void RaiseIfPressed(Func<TraySettings, TraySettings> change)
    {
        if (!syncing)
        {
            Raise(change);
        }
    }

    private void Raise(Func<TraySettings, TraySettings> change) => Changed?.Invoke(this, change);

    private void ApplyTheme()
    {
        palette = WindowsTheme.Palette;
        BackColor = palette.Base;
        ForeColor = palette.Text;
        viewport.BackColor = palette.Base;
        viewport.Palette = palette;
        content.BackColor = palette.Base;
        footer.BackColor = palette.Base;
        foreach (Label header in headers)
        {
            header.ForeColor = palette.Text;
        }

        foreach (Card card in cards)
        {
            card.Palette = palette;
        }

        foreach (ChoiceBox box in new[] { languageBox, notationBox, accidentalsBox, rangeBox, lightBox, delayBox, outputBox, inputBox })
        {
            box.Palette = palette;
        }

        foreach (ToggleSwitch toggle in new[] { certaintyToggle, notesToggle, motionToggle, panelOnStartToggle, startupToggle, updatesToggle })
        {
            toggle.Palette = palette;
        }

        foreach (HotkeyField field in new[] { panelHotkeyBox, copyHotkeyBox })
        {
            field.Palette = palette;
        }

        welcomeButton.Palette = palette;
        restoreButton.Palette = palette;
        uninstallButton.Palette = palette;
        closeButton.Palette = palette;
        noticesLink.ForeColor = palette.MutedText;
        noticesLink.LinkColor = noticesLink.ActiveLinkColor = noticesLink.VisitedLinkColor = palette.Link;
        footer.Invalidate();

        PaintHotkeyMessage(palette);

        if (IsHandleCreated)
        {
            DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.UseDarkTitleBar(Handle, WindowsTheme.IsDark);
    }

    /// <summary>The fit to the screen the window is shown on is made while it is still cloaked, so what appears is already the right size.</summary>
    protected override void SetVisibleCore(bool value) => Reveal.SetVisible(this, value, visible =>
    {
        base.SetVisibleCore(visible);
        if (visible)
        {
            FitToContent();
        }
    });

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            themeSubscription.Dispose();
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

    private void Bind(Action set)
    {
        textBindings.Add(set);
        set();
    }

    /// <summary>A header and the card under it; the header's words follow the language.</summary>
    private Card AddSection(Func<string> title, Font strong)
    {
        var header = new Label { AutoSize = true, Font = strong, UseMnemonic = false };
        Bind(() => header.Text = title());
        var card = new Card();
        headers.Add(header);
        cards.Add(card);
        content.Controls.Add(header);
        content.Controls.Add(card);
        return card;
    }

    /// <summary>A row of a card: the name of the setting and its caption (if it has one), and the control that changes it.</summary>
    private SettingRow AddRow(Card card, Control control, Func<string> label, Func<string>? caption = null)
    {
        var row = new SettingRow(control);
        Bind(() =>
        {
            row.LabelText = label();
            row.CaptionText = caption?.Invoke();
        });
        card.Controls.Add(row);
        return row;
    }

    private static string HotkeyLabel(HotkeyAction action) =>
        action == HotkeyAction.TogglePanel ? Strings.Settings_HotkeyPanelLabel : Strings.Settings_HotkeyCopyLabel;

    private void AddHotkeyRow(Card card, HotkeyField field, HotkeyAction action)
    {
        var row = new SettingRow(field);
        Bind(() =>
        {
            row.LabelText = HotkeyLabel(action);
            // what a screen reader says on arriving in the box is its own, fuller name, not the row's
            field.SetAccessible(action == HotkeyAction.TogglePanel ? Strings.Settings_HotkeyPanelBoxName : Strings.Settings_HotkeyCopyBoxName, null);
            field.ClearButton.Text = Strings.Settings_Clear;
            field.ClearButton.AccessibleName = action == HotkeyAction.TogglePanel ? Strings.Settings_ClearPanelName : Strings.Settings_ClearCopyName;
        });
        card.Controls.Add(row);
    }

    /// <summary>The light's two settings mean nothing while the animation is off, by the person or by Windows: they are disabled then, and
    /// say so with the note under them.</summary>
    private void UpdateLightEnabled() => lightBox.Enabled = delayBox.Enabled = motionToggle.Checked && readsWindowsAnimation();

    private void SelectLanguage(string? tag) =>
        languageBox.SelectedItem = languageBox.Items.Cast<LanguageChoice>().FirstOrDefault(choice => choice.Tag == tag);

    private void SelectNotation(KeyNotationStyle style) =>
        notationBox.SelectedItem = NotationChoices.All.First(choice => choice.Style == style);

    /// <summary>The words on the four drop-downs' entries, in the language the app speaks now. The entry chosen stays chosen, and
    /// refilling is not the person choosing, so nothing is raised.</summary>
    private void FillChoices()
    {
        bool wasSyncing = syncing;
        syncing = true;
        try
        {
            KeyNotationStyle? style = (notationBox.SelectedItem as NotationChoice)?.Style;
            notationBox.Items.Clear();
            foreach (NotationChoice choice in NotationChoices.All)
            {
                notationBox.Items.Add(choice);
            }

            if (style is { } notation)
            {
                SelectNotation(notation);
            }

            bool hadLanguage = languageBox.SelectedItem is LanguageChoice;
            string? language = (languageBox.SelectedItem as LanguageChoice)?.Tag;
            languageBox.Items.Clear();
            foreach (LanguageChoice choice in LanguageChoices.All(readsWindowsLanguage()))
            {
                languageBox.Items.Add(choice);
            }

            if (hadLanguage)
            {
                SelectLanguage(language);
            }

            Refill(accidentalsBox, Enum.GetValues<Accidentals>().Select(accidentals => new Choice<Accidentals>(accidentals, accidentals switch
            {
                Accidentals.Sharps => Strings.Settings_AccidentalsSharps,
                Accidentals.Flats => Strings.Settings_AccidentalsFlats,
                _ => Strings.Settings_AccidentalsAutomatic,
            })));
            Refill(rangeBox, Enum.GetValues<BpmRange>().Select(range => new Choice<BpmRange>(range, DisplayText.RangeLabel(range))));
            Refill(lightBox, Enum.GetValues<LightFollows>().Select(follows => new Choice<LightFollows>(follows, follows switch
            {
                LightFollows.Beat => Strings.Settings_LightBeat,
                LightFollows.Peaks => Strings.Settings_LightPeaks,
                _ => Strings.Settings_LightOff,
            })));
            Refill(delayBox, Enumerable.Range(0, (TraySettings.LightDelayMaximum / TraySettings.LightDelayStep) + 1)
                .Select(step => step * TraySettings.LightDelayStep)
                .Select(milliseconds => new Choice<int>(milliseconds, Words.Format(Strings.Settings_LightDelayValue, milliseconds)))
                .Prepend(new Choice<int>(AutomaticDelay, Strings.Settings_LightDelayAutomatic)));
            FillDeviceBoxes();
        }
        finally
        {
            syncing = wasSyncing;
        }
    }

    private static void Refill<T>(ComboBox box, IEnumerable<Choice<T>> choices)
        where T : struct
    {
        T? selected = (box.SelectedItem as Choice<T>)?.Value;
        box.Items.Clear();
        foreach (Choice<T> choice in choices)
        {
            box.Items.Add(choice);
        }

        if (selected is { } value)
        {
            SelectChoice(box, value);
        }
    }

    /// <summary>Every word the window has, in the language the app speaks now. The constructor builds the window with it and a change of language
    /// calls it again, then the window is laid out again, since the same words may need more room.</summary>
    public void ApplyText()
    {
        FillChoices();
        foreach (Action set in textBindings)
        {
            set();
        }

        panelHotkeyBox.ApplyText();
        copyHotkeyBox.ApplyText();

        // The line under the shortcuts says how to start, or what to press: those are regenerated. A refusal or an outcome was written for one
        // moment, so it gives way to how to start.
        if (hotkeyLine is HotkeyLine.Recording)
        {
            hotkeyMessage.Text = SettingsHotkeyText.Recording;
        }
        else
        {
            ShowHotkeyLine(HotkeyLine.Rest, SettingsHotkeyText.Rest, announce: false);
        }

        FitToContent();
    }

    private void ApplyNoticesLink(bool hasNotices)
    {
        string about = Words.Format(Strings.Settings_About, DisplayText.AppName, AppVersion.Display);
        string licences = Strings.Settings_Licences;
        noticesLink.Text = hasNotices ? $"{about} · {licences}" : about;
        noticesLink.LinkArea = hasNotices ? new LinkArea(about.Length + 3, licences.Length) : new LinkArea(0, 0);
        noticesLink.AccessibleName = hasNotices ? Words.Format(Strings.Settings_NoticesLinkName, about, licences) : about;
    }

    private static void SelectChoice<T>(ComboBox box, T value)
        where T : struct
    {
        foreach (object? item in box.Items)
        {
            if (item is Choice<T> choice && EqualityComparer<T>.Default.Equals(choice.Value, value))
            {
                box.SelectedItem = item;
                return;
            }
        }
    }

    private sealed record Choice<T>(T Value, string Text)
    {
        public override string ToString() => Text;
    }
}

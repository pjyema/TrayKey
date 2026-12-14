// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Updating;

/// <summary>The window that offers a newer version and installs it: what is new, three answers (install, skip, later), then a progress bar while the
/// setup program downloads and a line of words for each step after it, or for what went wrong with a way forward. It is built like Settings (a base
/// with a card on it, palette colours, the system's title bar) and is one window whose stage changes (<see cref="UpdateStage"/>), so the person
/// always has the same place to look. It decides nothing: it raises <see cref="Chosen"/> and is told what happens next, by
/// <see cref="UpdateHost"/>. While nothing is downloading it runs nothing, and the bar jumps from one report to the next, so no timer or
/// animation exists for the <i>Animate</i> setting to turn off.</summary>
internal sealed class UpdateWindow : Form
{
    private const int LogicalWidth = 480;
    private const int LogicalNotesMaximum = 200;
    private const int LogicalNotesMinimum = 56;
    private const int LogicalProgressGap = Spacing.M;

    private readonly string currentVersion;
    private readonly List<Font> fonts = [];
    private readonly Label heading = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label body = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label notesTitle = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label notesText = new();
    private readonly Card notesCard = new();
    private readonly ScrollViewport notesViewport;
    private readonly LinkLabel releaseLink = new() { AutoSize = true, UseMnemonic = false, LinkBehavior = LinkBehavior.AlwaysUnderline };
    private readonly Label status = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label problem = new() { AutoSize = true, UseMnemonic = false, AccessibleRole = AccessibleRole.Alert };
    private readonly ProgressLine bar = new();
    private readonly FluentButton installButton = new() { Kind = FluentButtonKind.Accent, MinimumLogicalWidth = 96 };
    private readonly FluentButton skipButton = new() { MinimumLogicalWidth = 96 };
    private readonly FluentButton laterButton = new() { MinimumLogicalWidth = 96 };
    private readonly FluentButton cancelButton = new() { MinimumLogicalWidth = 96 };
    private readonly FluentButton tryAgainButton = new() { Kind = FluentButtonKind.Accent, MinimumLogicalWidth = 96 };
    private readonly FluentButton pageButton = new() { MinimumLogicalWidth = 96 };
    private readonly FluentButton closeButton = new() { MinimumLogicalWidth = 96 };
    private readonly Icon? appIcon = AppIcon.Load();
    private readonly IDisposable themeSubscription;
    private ThemePalette palette = WindowsTheme.Palette;      // read when the theme changes, not on every paint: it reads the registry
    private ReleaseInfo? release;
    private bool canInstall = true;
    private UpdateStage stage;
    private UpdateFailure failure;
    private DownloadProgress downloaded;
    private bool answered;
    private Rectangle? workingArea;

    public UpdateWindow(string currentVersion)
    {
        this.currentVersion = currentVersion;
        Font = Own(Typeface.Of(Typeface.Body));
        heading.Font = Own(Typeface.Strong(Typeface.Subtitle));
        notesTitle.Font = Own(Typeface.BodyStrong());
        notesText.Font = Font;

        SuspendLayout();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);

        notesCard.Controls.Add(new CardMessage(notesText));
        notesViewport = new ScrollViewport(notesCard) { TabStop = false };

        // The order the buttons can be tabbed to is the order of the offer, then of the other stages.
        foreach (Control control in new Control[]
        {
            heading, body, notesTitle, notesViewport, releaseLink, status, problem, bar, installButton, skipButton, laterButton, cancelButton,
            tryAgainButton, pageButton, closeButton,
        })
        {
            Controls.Add(control);
        }

        installButton.Click += (_, _) => Raise(UpdateChoice.Install);
        tryAgainButton.Click += (_, _) => Raise(UpdateChoice.Install);
        cancelButton.Click += (_, _) => Raise(UpdateChoice.Cancel);
        skipButton.Click += (_, _) => Dismiss(UpdateChoice.Skip);
        laterButton.Click += (_, _) => Dismiss(UpdateChoice.Later);
        closeButton.Click += (_, _) => Dismiss(UpdateChoice.Later);
        pageButton.Click += (_, _) => Raise(UpdateChoice.OpenReleasePage);
        releaseLink.LinkClicked += (_, _) => OpenReleasePage();
        ResumeLayout(performLayout: false);

        // Everything above is in logical units; scale it once, so what is fitted below is in device pixels and not scaled a second time.
        PerformAutoScale();

        ApplyTheme();
        themeSubscription = WindowsTheme.Follow(this, ApplyTheme);
        Render();
    }

    /// <summary>The person chose something, or closed the window (<see cref="UpdateChoice.Cancel"/> while the download runs, else
    /// <see cref="UpdateChoice.Later"/>).</summary>
    public event EventHandler<UpdateChoice>? Chosen;

    /// <summary>What the window is showing.</summary>
    internal UpdateStage Stage => stage;

    /// <summary>The version on offer.</summary>
    internal ReleaseInfo? Release => release;

    internal FluentButton InstallButton => installButton;

    internal FluentButton SkipButton => skipButton;

    internal FluentButton LaterButton => laterButton;

    internal FluentButton DownloadCancelButton => cancelButton;

    internal FluentButton TryAgainButton => tryAgainButton;

    internal FluentButton ReleasePageButton => pageButton;

    internal FluentButton FailureCloseButton => closeButton;

    internal LinkLabel ReleaseLink => releaseLink;

    internal ProgressLine Bar => bar;

    internal Label StatusLabel => status;

    internal Label ProblemLabel => problem;

    internal Label NotesLabel => notesText;

    internal ScrollViewport NotesViewport => notesViewport;

    /// <summary>The screen's working area the window must fit in: the real one, unless a test says otherwise.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle WorkingArea
    {
        get => workingArea ?? Screen.FromControl(this).WorkingArea;
        set => workingArea = value;
    }

    /// <summary>Shows a version to install, with its notes, and the answers to it. Without a way to install it here (an unpacked copy) the
    /// window says so and offers the release page instead.</summary>
    public void ShowOffer(ReleaseInfo version, bool installable)
    {
        bool another = release?.Version != version.Version;
        release = version;
        canInstall = installable;
        stage = UpdateStage.Offer;
        answered = false;
        bar.Percent = 0;
        Render();
        if (another)
        {
            notesViewport.Offset = 0;
        }
    }

    /// <summary>The download has started or has come further. Within the stage only the bar and its line change, so nothing is laid out for a
    /// report.</summary>
    public void ShowDownloading(DownloadProgress progress)
    {
        downloaded = progress;
        if (stage == UpdateStage.Downloading)
        {
            bar.Percent = ProgressLine.PercentOf(progress.ReceivedBytes, progress.TotalBytes);
            status.Text = UpdateWords.Downloading(progress);
            status.AccessibleName = status.Text;
            return;
        }

        stage = UpdateStage.Downloading;
        bar.Percent = ProgressLine.PercentOf(progress.ReceivedBytes, progress.TotalBytes);
        Render();
    }

    /// <summary>The download is complete and is being checked: the bar is full and there is nothing to press.</summary>
    public void ShowVerifying()
    {
        stage = UpdateStage.Verifying;
        bar.Percent = 100;
        Render();
    }

    /// <summary>Setup has started and the app is about to close.</summary>
    public void ShowClosing()
    {
        stage = UpdateStage.Closing;
        bar.Percent = 100;
        Render();
    }

    /// <summary>The update did not go ahead: says why, in the colour of a problem, with the way forward.</summary>
    public void ShowFailed(UpdateFailure reason, ReleaseInfo version)
    {
        release = version;
        failure = reason;
        stage = UpdateStage.Failed;
        answered = false;
        Render();
    }

    /// <summary>Every word the window has, in the language the app speaks now, and the window laid out again for the room they need.</summary>
    public void ApplyText() => Render();

    /// <summary>What a change of DPI does to the window besides what WinForms does: nothing of its own is kept in device pixels, so only the
    /// fit is made again. For the tests, which cannot make Windows change a window's DPI.</summary>
    internal void FollowDpi() => FitToContent();

    private Font Own(Font font)
    {
        fonts.Add(font);
        return font;
    }

    private void Raise(UpdateChoice choice) => Chosen?.Invoke(this, choice);

    /// <summary>Asks for the page of the version on offer, which the app opens in the browser; the window stays where it is.</summary>
    internal void OpenReleasePage() => Raise(UpdateChoice.OpenReleasePage);

    /// <summary>An answer that also ends the conversation: it is given once, so closing the window after it says nothing more.</summary>
    private void Dismiss(UpdateChoice choice)
    {
        answered = true;
        Raise(choice);
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!answered)
        {
            answered = true;
            Raise(stage == UpdateStage.Downloading ? UpdateChoice.Cancel : UpdateChoice.Later);
        }
    }

    /// <summary>Sets the words, what is shown and which button Enter and Esc press for the stage the window is at, then fits the window.</summary>
    private void Render()
    {
        Text = Words.Format(Strings.Update_WindowTitle, DisplayText.AppName);
        AccessibleName = Text;
        if (release is not { } version)
        {
            return;
        }

        bool offering = stage == UpdateStage.Offer;
        bool working = stage is UpdateStage.Downloading or UpdateStage.Verifying or UpdateStage.Closing;
        bool failed = stage == UpdateStage.Failed;

        heading.Text = Words.Format(Strings.Update_Heading, version.Version);
        long size = version.Installer?.Size ?? 0;
        body.Text = canInstall
            ? Words.Format(Strings.Update_Body, currentVersion, UpdateWords.WholeMegabytes(size), DisplayText.AppName)
            : Strings.Update_NotInstalledCopy;
        notesTitle.Text = Strings.Update_NotesTitle;
        notesText.Text = string.IsNullOrWhiteSpace(version.Notes) ? Strings.Update_NoNotes : version.Notes.Trim();
        releaseLink.Text = Strings.Update_ReleasePage;
        releaseLink.LinkArea = new LinkArea(0, releaseLink.Text.Length);
        installButton.Text = Strings.Update_Install;
        skipButton.Text = Strings.Update_Skip;
        laterButton.Text = Strings.Update_Later;
        cancelButton.Text = Strings.Update_Cancel;
        tryAgainButton.Text = Strings.Update_TryAgain;
        pageButton.Text = Strings.Update_ReleasePage;
        closeButton.Text = Strings.Update_Close;
        status.Text = stage switch
        {
            UpdateStage.Downloading => UpdateWords.Downloading(downloaded),
            UpdateStage.Verifying => Strings.Update_Verifying,
            UpdateStage.Closing => Words.Format(Strings.Update_Installing, DisplayText.AppName),
            _ => string.Empty,
        };
        status.AccessibleName = status.Text;
        bar.AccessibleName = status.Text;
        problem.Text = failed ? UpdateWords.Failure(failure) : string.Empty;

        // The page is a link beside the offer, and the way forward when there is nothing to install or something went wrong.
        releaseLink.Visible = offering && canInstall;
        installButton.Visible = offering && canInstall;
        pageButton.Visible = (offering && !canInstall) || failed;
        pageButton.Kind = offering && !canInstall ? FluentButtonKind.Accent : FluentButtonKind.Standard;
        skipButton.Visible = offering;
        laterButton.Visible = offering;
        cancelButton.Visible = stage == UpdateStage.Downloading;
        tryAgainButton.Visible = failed && UpdateWords.CanTryAgain(failure);
        closeButton.Visible = failed;
        status.Visible = working;
        bar.Visible = working;
        problem.Visible = failed;

        Button? accept = offering ? (canInstall ? installButton : pageButton)
            : failed ? (tryAgainButton.Visible ? tryAgainButton : pageButton)
            : null;
        AcceptButton = accept;
        CancelButton = offering ? laterButton : failed ? closeButton : stage == UpdateStage.Downloading ? cancelButton : null;
        if (accept is not null && (ActiveControl is null || !ActiveControl.Visible))
        {
            ActiveControl = accept;
        }
        else if (accept is null && ActiveControl is { Visible: false })
        {
            ActiveControl = null;
        }

        FitToContent();
    }

    /// <summary>The window is 480 logical pixels wide and as tall as the stage needs, never past the working area (the notes shrink to leave
    /// room, as far as the buttons can wait for them).</summary>
    internal void FitToContent()
    {
        Rectangle area = WorkingArea;
        int frame = SizeFromClientSize(Size.Empty).Height;
        int clientMaximum = Math.Max(1, area.Height - LogicalToDeviceUnits(Spacing.Xxl) - frame);

        // The notes give way first, down to a few lines: they scroll, and the buttons must stay on the screen.
        int notes = LogicalToDeviceUnits(LogicalNotesMaximum);
        int height = LayOut(apply: false, notes);
        if (height > clientMaximum)
        {
            notes = Math.Max(LogicalToDeviceUnits(LogicalNotesMinimum), notes - (height - clientMaximum));
            height = LayOut(apply: false, notes);
        }

        ClientSize = new Size(LogicalToDeviceUnits(LogicalWidth), Math.Min(height, clientMaximum));
        _ = LayOut(apply: true, notes);
        if (IsHandleCreated && Visible && area.IntersectsWith(Bounds))
        {
            Location = PanelPlacement.Keep(Bounds, Size, area);
        }
    }

    /// <summary>Places what the stage shows, one piece under another, and says how tall the client area has to be. With <paramref name="apply"/>
    /// false it only measures. The notes are at most <paramref name="notesMaximum"/> tall, whatever they need.</summary>
    private int LayOut(bool apply, int notesMaximum)
    {
        int pad = LogicalToDeviceUnits(Spacing.Xl);
        int width = LogicalToDeviceUnits(LogicalWidth);
        int inner = width - (2 * pad);
        int y = pad;

        y += Place(heading, pad, y, inner, apply) + LogicalToDeviceUnits(Spacing.S);
        y += Place(body, pad, y, inner, apply) + LogicalToDeviceUnits(Spacing.L);
        if (notesViewport.Visible)
        {
            y += Place(notesTitle, pad, y, inner, apply) + LogicalToDeviceUnits(Spacing.S);
            int cardWidth = ScrollViewport.ContentWidthAt(inner, DeviceDpi);
            int notesHeight = Math.Min(notesCard.GetPreferredSize(new Size(cardWidth, 0)).Height, notesMaximum);
            if (apply)
            {
                notesViewport.SetBounds(pad, y, inner, notesHeight);
                notesViewport.Refit();
            }

            y += notesHeight + LogicalToDeviceUnits(Spacing.L);
        }

        if (releaseLink.Visible)
        {
            y += Place(releaseLink, pad, y, inner, apply) + LogicalToDeviceUnits(Spacing.L);
        }

        if (status.Visible)
        {
            y += Place(status, pad, y, inner, apply) + LogicalToDeviceUnits(LogicalProgressGap);
            int barHeight = bar.GetPreferredSize(new Size(inner, 0)).Height;
            if (apply)
            {
                bar.SetBounds(pad, y, inner, barHeight);
            }

            y += barHeight + LogicalToDeviceUnits(Spacing.L);
        }

        if (problem.Visible)
        {
            y += Place(problem, pad, y, inner, apply) + LogicalToDeviceUnits(Spacing.L);
        }

        FluentButton[] buttons = [.. new[] { installButton, tryAgainButton, pageButton, skipButton, laterButton, cancelButton, closeButton }
            .Where(button => button.Visible)];
        y = buttons.Length > 0 ? PlaceButtons(buttons, pad, y, inner, apply) : y - LogicalToDeviceUnits(Spacing.L);
        return y + pad;
    }

    /// <summary>Wraps <paramref name="control"/> to <paramref name="width"/>, puts it at the point given and says how tall it is.</summary>
    private static int Place(Control control, int x, int y, int width, bool apply)
    {
        control.MaximumSize = new Size(width, 0);
        Size size = control.GetPreferredSize(new Size(width, 0));
        if (apply)
        {
            control.SetBounds(x, y, size.Width, size.Height);
        }

        return size.Height;
    }

    /// <summary>The buttons right-aligned in rows that begin where the last row ended, left to right in the order given; a language that makes
    /// them too wide for one row wraps them rather than cutting them. Returns the bottom of the last row.</summary>
    private int PlaceButtons(FluentButton[] buttons, int x, int y, int width, bool apply)
    {
        int gap = LogicalToDeviceUnits(Spacing.S);
        List<List<(FluentButton Button, Size Size)>> rows = [[]];
        int used = 0;
        foreach (FluentButton button in buttons)
        {
            Size size = button.GetPreferredSize(Size.Empty);
            if (rows[^1].Count > 0 && used + gap + size.Width > width)
            {
                rows.Add([]);
                used = 0;
            }

            used += (rows[^1].Count > 0 ? gap : 0) + size.Width;
            rows[^1].Add((button, size));
        }

        foreach (List<(FluentButton Button, Size Size)> row in rows)
        {
            int left = x + width - (row.Sum(entry => entry.Size.Width) + (gap * (row.Count - 1)));
            foreach ((FluentButton button, Size size) in row)
            {
                if (apply)
                {
                    button.SetBounds(left, y, size.Width, size.Height);
                }

                left += size.Width + gap;
            }

            y += row.Max(entry => entry.Size.Height) + (row == rows[^1] ? 0 : gap);
        }

        return y;
    }

    private void ApplyTheme()
    {
        palette = WindowsTheme.Palette;
        BackColor = palette.Base;
        ForeColor = palette.Text;
        foreach (Label label in new[] { heading, body, notesTitle, status })
        {
            label.ForeColor = palette.Text;
        }

        problem.ForeColor = palette.Problem;
        notesText.ForeColor = palette.Text;
        notesCard.Palette = palette;
        notesViewport.BackColor = palette.Base;
        notesViewport.Palette = palette;
        releaseLink.ForeColor = palette.Text;
        releaseLink.LinkColor = releaseLink.ActiveLinkColor = releaseLink.VisitedLinkColor = palette.Link;
        bar.Palette = palette;
        foreach (FluentButton button in new[] { installButton, skipButton, laterButton, cancelButton, tryAgainButton, pageButton, closeButton })
        {
            button.Palette = palette;
        }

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
}

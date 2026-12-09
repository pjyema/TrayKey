// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>
/// What the window shows under the song's name when there is no result: while a song is analysed, a line that says it is working (with the time so
/// far), the chips of the stages and <i>Cancel</i>; when it could not be, the message and <i>Open another file…</i>. It holds no bar and no
/// percentage, because nothing here knows how much is done. The tile and the name above it belong to the window, which places all of them in one
/// centred column (<see cref="AnalysisLayout"/>); this is only what is under them, and it asks the window to cancel or open, never to do either.
/// </summary>
internal sealed class AnalysisLoadingView : Panel
{
    private readonly Label working = new() { Name = "AnalysisWorking" };
    private readonly StageChips stages = new() { Name = "AnalysisStages" };
    private readonly FluentButton cancel = new() { Name = "AnalysisCancel" };
    private readonly Label message = new() { Name = "AnalysisMessage" };
    private readonly FluentButton open = new() { Name = "AnalysisOpenProblem", Kind = FluentButtonKind.Accent };

    public AnalysisLoadingView()
    {
        Name = "AnalysisLoading";
        AccessibleRole = AccessibleRole.Grouping;
        foreach (Label label in new[] { working, message })
        {
            label.AutoSize = false;
            label.UseMnemonic = false;
            label.TextAlign = ContentAlignment.TopCenter;
        }

        cancel.Click += (_, _) => CancelRequested?.Invoke(this, EventArgs.Empty);
        open.Click += (_, _) => OpenAnotherRequested?.Invoke(this, EventArgs.Empty);
        Controls.AddRange([working, stages, cancel, message, open]);
        ShowNothing();
        ApplyText();
    }

    /// <summary>The person pressed <i>Cancel</i>.</summary>
    public event EventHandler? CancelRequested;

    /// <summary>The person pressed <i>Open another file…</i> under a problem's message.</summary>
    public event EventHandler? OpenAnotherRequested;

    internal FluentButton CancelButton => cancel;

    internal FluentButton OpenButton => open;

    internal Label Working => working;

    internal Label Message => message;

    internal StageChips Stages => stages;

    /// <summary>The palette of the ground the view stands on (the window's base).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        set
        {
            stages.Palette = value;
            cancel.Palette = value;
            open.Palette = value;
            working.ForeColor = value.MutedText;
            message.ForeColor = value.Text;
        }
    }

    /// <summary>A song is being analysed: the working line, the chips (all waiting) and <i>Cancel</i>.</summary>
    public void ShowAnalysing()
    {
        stages.Reset();
        working.Visible = stages.Visible = cancel.Visible = true;
        message.Visible = open.Visible = false;
    }

    /// <summary>A problem: <paramref name="text"/> and a way to open another file.</summary>
    public void ShowProblem(string text)
    {
        message.Text = text;
        working.Visible = stages.Visible = cancel.Visible = false;
        message.Visible = open.Visible = true;
    }

    /// <summary>Nothing to say (a result is shown).</summary>
    public void ShowNothing() => working.Visible = stages.Visible = cancel.Visible = message.Visible = open.Visible = false;

    public void ApplyText()
    {
        cancel.Text = Strings.Analysis_Cancel;
        open.Text = Strings.Analysis_OpenAnother;
        AccessibleName = Strings.Analysis_ProgressName;
        stages.ApplyText();
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Shell;

/// <summary>A brief confirmation for something the person did from another program: "Copied  Am · 128 BPM" after a hotkey, which would otherwise do
/// its work in silence. It never takes focus (a window that stole the keyboard from a person typing in, or mixing with, another program
/// would be worse than no confirmation), sits where the panel would, against the taskbar's edge, goes by itself, and is announced to a
/// screen reader as an alert.</summary>
internal sealed class ToastWindow : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int LogicalMaximumWidth = 360;

    private readonly Label message;
    private readonly Font font = Typeface.Of(Typeface.Body);
    private const int DefaultLingerMilliseconds = 2200;

    private readonly System.Windows.Forms.Timer timer = new() { Interval = DefaultLingerMilliseconds };

    public ToastWindow()
    {
        SuspendLayout();
        Text = DisplayText.AppName;
        AccessibleName = DisplayText.AppName;
        AccessibleRole = AccessibleRole.Alert;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Padding = new Padding(16, 10, 16, 10);

        // Docked, so that the form's padding is respected: a free label would sit in the corner and ignore it.
        message = new Label
        {
            AutoSize = true,
            Font = font,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            MaximumSize = new Size(LogicalMaximumWidth - 32, 0),
            Dock = DockStyle.Fill,
        };
        Controls.Add(message);
        ResumeLayout(performLayout: false);
        PerformAutoScale();

        timer.Tick += (_, _) => Hide();
        ApplyTheme();
    }

    protected override void SetVisibleCore(bool value) => Reveal.SetVisible(this, value, base.SetVisibleCore);

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= WsExNoActivate | WsExToolWindow;
            return parameters;
        }
    }

    /// <summary>Shows <paramref name="text"/> by the tray for <paramref name="lingerMilliseconds"/> (a sentence needs longer than a word).</summary>
    public void ShowText(string text, Point anchor, int lingerMilliseconds = DefaultLingerMilliseconds)
    {
        timer.Interval = lingerMilliseconds;
        ApplyTheme();
        message.Text = text;
        AccessibleDescription = text;
        Size = message.GetPreferredSize(Size.Empty) + new Size(Padding.Horizontal, Padding.Vertical);

        Screen screen = Screen.FromPoint(anchor);
        Location = PanelPlacement.Locate(screen.Bounds, screen.WorkingArea, anchor, Size, LogicalToDeviceUnits(PanelPlacement.FlyoutGap));
        Show();
        timer.Stop();
        timer.Start();
    }

    private void ApplyTheme()
    {
        ThemePalette palette = WindowsTheme.Palette;
        BackColor = palette.Surface;
        message.ForeColor = palette.Text;
        if (IsHandleCreated)
        {
            DwmWindow.Apply(Handle, palette, WindowsTheme.IsDark);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.Apply(Handle, WindowsTheme.Palette, WindowsTheme.IsDark);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            font.Dispose();
        }

        base.Dispose(disposing);
    }
}

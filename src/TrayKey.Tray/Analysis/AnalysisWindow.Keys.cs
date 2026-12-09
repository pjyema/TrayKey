// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.App;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <content>The keyboard: what a key does in the window, decided from the control the key is addressed to (never from <c>ActiveControl</c>, which
/// can lag a message), and the focus handed back to the resting control after a click, so that Space plays or pauses and never presses the button
/// last clicked. Space and K play or pause, the arrows and J and L move five seconds, Home and End go to the ends and Ctrl+O asks
/// for another song.</content>
internal sealed partial class AnalysisWindow
{
    /// <summary>Bit 30 of a key message's <c>lParam</c>: the key was already down, so this message is the keyboard repeating it.</summary>
    private const long KeyWasDown = 0x40000000;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        ProcessKey(Control.FromChildHandle(msg.HWnd), keyData, ((long)msg.LParam & KeyWasDown) != 0) || base.ProcessCmdKey(ref msg, keyData);

    /// <summary>What the window does with <paramref name="keyData"/> sent to <paramref name="target"/>; true if it took the key. A key that
    /// repeats while held is taken without playing or pausing again.</summary>
    internal bool ProcessKey(Control? target, Keys keyData, bool repeat = false)
    {
        if (keyData == (Keys.Control | Keys.O))
        {
            OpenAnotherRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (report is null || (keyData & Keys.Modifiers) != 0)
        {
            return false;
        }

        if (UsesKey(target, keyData))
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Space or Keys.K or Keys.MediaPlayPause:
                if (!repeat)
                {
                    TogglePlayback();
                }

                return true;
            case Keys.Left or Keys.J:
                Skip(-TransportBar.SkipSeconds);
                return true;
            case Keys.Right or Keys.L:
                Skip(TransportBar.SkipSeconds);
                return true;
            case Keys.Up:
                NudgeVolume(VolumeStep);
                return true;
            case Keys.Down:
                NudgeVolume(-VolumeStep);
                return true;
            case Keys.M:
                ToggleMute();
                return true;
            case Keys.Home:
                SeekTo(0);
                return true;
            case Keys.End:
                SeekToEnd();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Whether <paramref name="target"/> uses <paramref name="key"/> for itself, so that the window leaves it alone: a button presses on
    /// Space and a choice box opens; a text box takes the letters; the timeline, the choice box (a list open or not) and the volume
    /// slider take the arrows, Home and End.</summary>
    internal static bool UsesKey(Control? target, Keys key) => key switch
    {
        Keys.Space => target is ButtonBase or ComboBox,
        Keys.K or Keys.J or Keys.L or Keys.M => target is TextBoxBase,
        Keys.Left or Keys.Right or Keys.Home or Keys.End => target is ChordTimeline or ComboBox or TextBoxBase or VolumeSlider,
        Keys.Up or Keys.Down => target is ChordTimeline or ComboBox or TextBoxBase or VolumeSlider,
        _ => false,
    };

    /// <summary>The tooltip a control of the window has.</summary>
    internal string TipFor(Control control) => tips.GetToolTip(control) ?? string.Empty;

    /// <summary>The tab order (the resting focus, the song's views, the foot) and the focus handed back after a click.</summary>
    private void BuildKeys()
    {
        // The modules come before the foot in the order, though the foot is built first: the view of a song is read top to bottom.
        scroller.TabIndex = 1;
        foot.TabIndex = 2;
        loading.TabIndex = 3;
        scroller.HomeAndEndScroll = false;     // they go to the song's ends here
        foreach (Control control in new Control[]
            { transport.BackButton, transport.PlayPauseButton, transport.ForwardButton, transport.MuteButton, openButton, wave, tempoLane })
        {
            control.MouseUp += (_, e) => HandFocusBack(control, e);
        }
    }

    /// <summary>A click with the pointer leaves the focus on the control clicked, where the next Space would press it again: the focus goes back
    /// to the resting control once the click has been handled. A button pressed from the keyboard keeps it, as the person is tabbing.</summary>
    private void HandFocusBack(Control clicked, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && clicked.ClientRectangle.Contains(e.Location))
        {
            UiThread.Post(this, RestFocus);
        }
    }

    private void RestFocus()
    {
        if (!IsDisposed && !restingFocus.Focus())
        {
            ActiveControl = restingFocus;      // the window is not the active one (a dialog is up): the next time it is, the focus is here
        }
    }
}

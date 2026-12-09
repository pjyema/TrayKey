// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.App;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <content>What the panel does when the DPI of the window it is in changes.</content>
internal sealed partial class InfoPanel
{
    /// <summary>The panel's DPI changed (a resolution or scale change while the app runs, or a move to a monitor of another scale). WinForms
    /// scales the form, its layout and the fonts set on its controls, but not the fonts a control keeps for its own painting, and nothing
    /// measured from them: those follow at once, and the panel is laid out again from the state it last had, at the new scale, before it is
    /// next seen.</summary>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ScaleFonts(DpiFonts.Factor(e.DeviceDpiOld, e.DeviceDpiNew));

        // Windows tells the controls inside a window of the new DPI after it has told the window, so a layout made here would measure them at
        // the old one: it waits until the message is done with.
        UiThread.Post(this, LayOutAgain);
    }

    /// <summary>What a change of DPI does to the panel besides what WinForms does, in one step. For the tests, which cannot make Windows change a
    /// window's DPI.</summary>
    internal void FollowDpi(float factor)
    {
        ScaleFonts(factor);
        LayOutAgain();
    }

    private void ScaleFonts(float factor)
    {
        // The key's name changes font between a key and a message, and setting a font on a control says it is the font for the DPI the control
        // is at: the two it is given must be the ones for the DPI it is at now. The ones it was built with stay as they are, WinForms having
        // them in its keeping until the panel goes.
        content.FollowFonts(font => Own(DpiFonts.Scaled(font, factor)));

        foreach (Control control in Descendants(this))
        {
            (control as IOwnsDpiFonts)?.ScaleFonts(factor);
        }
    }

    /// <summary>Lays out the latest state again. A hidden panel only remembers that, and the first <see cref="ShowNearTray"/> does it, as for any
    /// state that came while it was hidden.</summary>
    private void LayOutAgain()
    {
        // WinForms scales what is inside a form when its DPI changes, but not the form's own padding.
        Padding = new Padding(LogicalToDeviceUnits(LogicalPadding));
        PanelState latest = pending ?? content.State;
        if (Visible)
        {
            pending = null;
            Apply(latest);
            Reposition();
        }
        else
        {
            pending = latest;
        }
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));
}

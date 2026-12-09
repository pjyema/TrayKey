// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.App;

/// <summary>What the notification area shows of the app: the icon, its tooltip and the balloons. The icon is the Camelot code on its wheel colour,
/// translucent while provisional; a grey note while nothing is playing. Only rebuilt when it actually changes. It never animates: the
/// panel's tile moves, but the icon is a GDI icon made from a bitmap and destroyed at once, and a moving one would make one every frame.</summary>
internal sealed class TrayIconPresenter : IDisposable
{
    private readonly NotifyIcon icon;
    private string iconKey = string.Empty;
    private Icon? currentIcon;

    public TrayIconPresenter(ContextMenuStrip menu, Action leftClicked, bool visible = true)
    {
        icon = new NotifyIcon
        {
            ContextMenuStrip = menu,
            Text = DisplayText.AppName,
            Visible = visible,
        };
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                leftClicked();
            }
        };
    }

    internal Icon? Current => currentIcon;

    public string Tooltip
    {
        get => icon.Text;
        set => icon.Text = value;
    }

    /// <summary>Draws the icon again if what it shows has changed since the last time: the key of <paramref name="reading"/>, listening
    /// paused or not, the notation, the size the taskbar wants.</summary>
    public void Update(ListeningReading? reading, bool paused, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic)
    {
        KeyEstimate? key = reading?.Key;
        bool idle = paused || reading is null || reading.State == ListeningState.Idle;

        (string text, Color colour, bool faded) = key is null || idle
            ? (KeyGlyphs.Idle, CamelotBadge.IdleColour, paused)
            : (DisplayText.Code(key.Key, notation, accidentals), CamelotBadge.ColourOf(key.Key), !key.IsSettled);

        int size = DisplayMetrics.TrayIconSize();
        string next = $"{text}|{colour.ToArgb()}|{faded}|{size}";
        if (next == iconKey)
        {
            return;
        }

        using Bitmap bitmap = CamelotBadge.Render(text, colour, size, faded);
        Icon made = CamelotBadge.ToIcon(bitmap);
        icon.Icon = made;
        currentIcon?.Dispose();
        currentIcon = made;
        iconKey = next;
    }

    public void Balloon(int milliseconds, string title, string text, ToolTipIcon kind) => icon.ShowBalloonTip(milliseconds, title, text, kind);

    /// <summary>Takes the icon out of the notification area: an app that is quitting must, or Windows leaves a ghost of it until the
    /// pointer passes.</summary>
    public void Hide() => icon.Visible = false;

    public void Dispose()
    {
        icon.Dispose();
        currentIcon?.Dispose();
    }
}

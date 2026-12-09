// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Styling;

/// <summary>Shows a window only once it has been painted. Windows shows a window it has just been told to show before anything is drawn in it,
/// over a default surface, and a form's controls then paint one at a time, so for a few frames the window is a frame with nothing in it, or
/// with patches of the wrong colour. The window is shown cloaked (it exists and is composed, but cannot be seen), everything in it is painted
/// at once, and only then is it uncloaked, so what appears is the finished window. .NET 11's <c>Form.FormRevealMode.Deferred</c> does the same;
/// this app is on .NET 10. Every call to the window manager is best effort, as in <see cref="DwmWindow"/>: a failure shows the window the
/// way it always was, and the window is uncloaked whatever happens.</summary>
internal static class Reveal
{
    private const int DwmaCloak = 13;
    private const uint RdwInvalidate = 0x0001;
    private const uint RdwErase = 0x0004;
    private const uint RdwAllChildren = 0x0080;
    private const uint RdwUpdateNow = 0x0100;
    private const uint RdwFrame = 0x0400;
    private const int FlushLimitMilliseconds = 100;

    /// <summary>Told each step a window takes as it is revealed ("cloak", "shown", "painted", "uncloak"), for the tests; null in the app.</summary>
    internal static Action<Form, string>? Observer { get; set; }

    /// <summary>What a form's <c>SetVisibleCore</c> does: <paramref name="setVisible"/> is the base class's. Hiding is as it was; showing a
    /// window that is not shown yet cloaks it before the first <c>ShowWindow</c> (a window made by this very call is cloaked the moment it
    /// exists), paints it and everything in it, and uncloaks it.</summary>
    internal static void SetVisible(Form form, bool visible, Action<bool> setVisible)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(setVisible);
        if (!visible || form.Visible)
        {
            setVisible(visible);
            return;
        }

        EventHandler cloakWhenMade = (_, _) => Cloak(form, on: true);
        form.HandleCreated += cloakWhenMade;
        try
        {
            if (form.IsHandleCreated)
            {
                Cloak(form, on: true);
            }

            setVisible(true);
            if (form.IsHandleCreated)
            {
                Observer?.Invoke(form, "shown");
                _ = User32.RedrawWindow(form.Handle, 0, 0, RdwInvalidate | RdwErase | RdwFrame | RdwAllChildren | RdwUpdateNow);
                Observer?.Invoke(form, "painted");

                // What was painted reaches the window manager's surface a moment later: one composed frame, waited for, so that the window is
                // not uncloaked as a frame with nothing in it (seen once in about fifteen openings without it). DwmFlush has no time limit and
                // does not return while nothing is composed (a display that is off), so it waits on another thread, for a tenth of a second.
                _ = Task.Run(Dwmapi.DwmFlush).Wait(FlushLimitMilliseconds);
            }
        }
        finally
        {
            form.HandleCreated -= cloakWhenMade;
            if (form.IsHandleCreated)
            {
                Cloak(form, on: false);
            }
        }
    }

    private static void Cloak(Form form, bool on)
    {
        Observer?.Invoke(form, on ? "cloak" : "uncloak");
        int value = on ? 1 : 0;
        _ = Dwmapi.DwmSetWindowAttribute(form.Handle, DwmaCloak, ref value, sizeof(int));
    }
}

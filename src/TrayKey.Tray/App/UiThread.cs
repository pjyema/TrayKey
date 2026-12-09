// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>Posts work to the UI thread from another thread.</summary>
internal static class UiThread
{
    /// <summary>Runs <paramref name="action"/> on <paramref name="target"/>'s thread, as that thread: <c>Control.BeginInvoke</c> would run it
    /// inside the <i>caller's</i> captured execution context, and the thread's UI culture is part of that context, so a listening loop
    /// started while the app was in English would post every reading and key name in English long after the person chose Spanish. With the
    /// flow suppressed nothing is captured and the work sees the UI thread's own language. A window that is gone or going (the app is
    /// quitting) drops the work.</summary>
    public static void Post(Control target, Action action)
    {
        if (target.IsDisposed)
        {
            return;
        }

        // Suppressing a flow that is already suppressed throws; then there is nothing captured to leave out.
        AsyncFlowControl? suppressed = ExecutionContext.IsFlowSuppressed() ? null : ExecutionContext.SuppressFlow();
        try
        {
            target.BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // The window is being torn down on exit; late work is simply dropped.
        }
        finally
        {
            suppressed?.Undo();
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>A message-only window on the UI thread (the pattern of the hotkey manager's): the frame thread posts to it, and its message loop
/// runs the frame, so a frame is always stepped on the UI thread and never allocates to get there.</summary>
internal sealed class FrameWindow : NativeWindow, IDisposable
{
    /// <summary><c>WM_APP + 1</c>; its <c>wParam</c> is the generation of the run that posted it.</summary>
    internal const int FrameMessage = 0x8001;

    private static readonly IntPtr MessageOnlyParent = new(-3);   // HWND_MESSAGE

    private readonly Action<int> posted;

    public FrameWindow(Action<int> posted)
    {
        this.posted = posted;
        CreateHandle(new CreateParams { Parent = MessageOnlyParent });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == FrameMessage)
        {
            posted((int)m.WParam);
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Shell;

/// <summary>Hears of a song from another copy of the app: <c>traykey.exe "song.mp3"</c> while the tray runs sends the path here, in a
/// <c>WM_COPYDATA</c> message, and exits. It is a message-only window (no window on screen, no timer, no thread: Windows delivers the message
/// on the UI thread) and every part of what it is sent is checked, since anything running as this person can send it a message: the signature,
/// the size, and that the path is a song the app decodes. A path that fails is logged without the path, which names a track, and never
/// shown. The song is opened after the message has been answered, not inside it, so that nothing the opening does can hold the sender's call.
/// Created and disposed on the UI thread.</summary>
internal sealed class FileOpenWindow : NativeWindow, IDisposable
{
    /// <summary>"KF", which says the message is for this window and not from a program that guessed its title.</summary>
    internal const int Signature = 0x4B46;

    /// <summary>The longest path Windows allows by its long-path form, in UTF-16 characters.</summary>
    internal const int MaxCharacters = 32767;

    /// <summary>The title the receiver is found by. Not a word a person reads.</summary>
    public static readonly string Caption = "TrayKey.FileOpen";

    private const int WmCopyData = 0x004A;
    private const int WmOpenPending = 0x8001;      // WM_APP + 1, posted to itself

    private static readonly IntPtr MessageOnlyParent = new(-3);   // HWND_MESSAGE

    private readonly Action<string> open;
    private readonly Action<string, string> log;
    private readonly Queue<string> pending = [];

    public FileOpenWindow(string caption, Action<string> open, Action<string, string> log)
    {
        this.open = open;
        this.log = log;
        CreateHandle(new CreateParams { Parent = MessageOnlyParent, Caption = caption });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmCopyData)
        {
            m.Result = Receive(m.LParam) ? 1 : 0;
            return;
        }

        if (m.Msg == WmOpenPending)
        {
            while (pending.TryDequeue(out string? path))
            {
                open(path);
            }

            return;
        }

        base.WndProc(ref m);
    }

    /// <summary>Takes in one message: true if it was a song that will be opened.</summary>
    private bool Receive(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero)
        {
            return false;
        }

        User32.CopyData data = Marshal.PtrToStructure<User32.CopyData>(lParam);
        if (data.Data != Signature || data.Pointer == IntPtr.Zero || data.Size == 0 || data.Size % 2 != 0 || data.Size > MaxCharacters * 2u)
        {
            return false;
        }

        string path = Marshal.PtrToStringUni(data.Pointer, (int)(data.Size / 2));
        if (!FileOpenRequest.IsAcceptable(path))
        {
            log("analysis", "a file to open was refused");
            return false;
        }

        pending.Enqueue(path);
        _ = User32.PostMessage(Handle, WmOpenPending, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }
}

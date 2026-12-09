// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;

namespace TrayKey.Tray.Tools;

/// <summary>The developer tools photograph the screen, and Windows will not copy it while the PC is locked or its display is off (there is no
/// desktop to copy: <c>CopyFromScreen</c> fails with "the handle is invalid"). This says so in one line, in place of a crash.</summary>
internal sealed class ScreenUnavailableException : Exception
{
    /// <summary>ERROR_INVALID_HANDLE, which is what Windows answers.</summary>
    private const int InvalidHandle = 6;

    public ScreenUnavailableException()
        : base(Explanation)
    {
    }

    public ScreenUnavailableException(string message)
        : base(message)
    {
    }

    public ScreenUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>What the tool prints. English, like the rest of the developer tools' output.</summary>
    public static string Explanation => "The screen is locked or switched off, so it cannot be photographed. Unlock it and run again.";

    /// <summary>Whether a failed screen copy was Windows saying there is no desktop to copy.</summary>
    public static bool IsCausedBy(Win32Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.NativeErrorCode == InvalidHandle;
    }
}

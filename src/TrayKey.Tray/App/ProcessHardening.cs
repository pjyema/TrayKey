// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Tray.Platform;

namespace TrayKey.Tray.App;

/// <summary>Settings of the process itself, made once at start.</summary>
internal static class ProcessHardening
{
    private const int TimerProcExceptionSuppression = 7;

    /// <summary>
    /// Windows swallows an exception raised in a timer or window callback unless told not to, and the program goes on in whatever state the
    /// exception left it. Telling it not to lets the exception reach the app's own handler, which writes it to the log. Returns <c>null</c>
    /// when it was done, otherwise what to log: a failure is not a reason to stop.
    /// </summary>
    public static string? DisableTimerExceptionSuppression() => DisableTimerExceptionSuppression(Call);

    internal static string? DisableTimerExceptionSuppression(Func<(bool Succeeded, int Error)> call)
    {
        (bool succeeded, int error) = call();
        return succeeded ? null : $"could not stop Windows swallowing exceptions raised in timer callbacks (error {error})";
    }

    private static (bool Succeeded, int Error) Call()
    {
        int suppress = 0;
        bool succeeded = User32.SetUserObjectInformation(Kernel32.GetCurrentProcess(), TimerProcExceptionSuppression, ref suppress, sizeof(int));
        return (succeeded, succeeded ? 0 : Marshal.GetLastPInvokeError());
    }
}

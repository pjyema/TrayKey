// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.App;

/// <summary>Has Windows start a new copy after a crash that no code here hears of: a fault in native code or a corrupted heap ends the process
/// where <see cref="CrashPolicy"/> is never called, and the icon just vanishes. It happened in Windows' own media-control library.</summary>
/// <remarks>
/// Windows restarts a registered program only after a crash or a hang, and only if it had run for a minute, so a crash at start cannot loop. A
/// copy that was itself started after a crash is registered only once it has run for <see cref="CrashPolicy.Steady"/>, by the same rule as
/// <see cref="CrashPolicy.Decide"/>. It is withdrawn as soon as the app deals with its own end: when the person quits, and when an exception
/// reaches <c>Program.ReportCrash</c>, which starts the copy itself or has decided not to.
/// </remarks>
internal sealed class NativeCrashRestart : IDisposable
{
    // RESTART_NO_HANG, RESTART_NO_PATCH, RESTART_NO_REBOOT: after a crash only. An update restarts the app itself, and after a reboot
    // Start with Windows does, where a second copy would only say the app is already running.
    private const int AfterACrashOnly = 2 | 4 | 8;

    private readonly Func<string, int, int> register;
    private readonly Action unregister;
    private readonly Lock gate = new();
    private readonly ITimer? later;
    private bool withdrawn;

    public NativeCrashRestart(bool startedAfterCrash)
        : this(startedAfterCrash, Kernel32.RegisterApplicationRestart, () => _ = Kernel32.UnregisterApplicationRestart(), TimeProvider.System)
    {
    }

    /// <summary>Takes the two calls to Windows and the clock, so a test can see what is asked and when.</summary>
    internal NativeCrashRestart(bool startedAfterCrash, Func<string, int, int> register, Action unregister, TimeProvider timers)
    {
        this.register = register;
        this.unregister = unregister;
        if (startedAfterCrash)
        {
            later = timers.CreateTimer(_ => Register(), null, CrashPolicy.Steady, Timeout.InfiniteTimeSpan);
        }
        else
        {
            Register();
        }
    }

    /// <summary>From now on Windows is not to restart the app. It is not asked again.</summary>
    public void Withdraw()
    {
        lock (gate)
        {
            if (withdrawn)
            {
                return;
            }

            withdrawn = true;
            later?.Dispose();
            unregister();
        }
    }

    // Not a withdrawal: the process ending does not need one, and after an unhandled error the registration has already been dealt with.
    public void Dispose() => later?.Dispose();

    private void Register()
    {
        lock (gate)
        {
            if (!withdrawn)
            {
                // A refusal (a negative result) leaves the app as it was without this: there is nothing to do about it.
                _ = register(CrashPolicy.RestartArgument, AfterACrashOnly);
            }
        }
    }
}

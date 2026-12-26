// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Tray.App;

/// <summary>What the tray does when it hits an error it cannot recover from, and how the log says it. A crash nobody can catch (one has happened
/// on the finalizer thread) is better as a line in the log and a second without the icon than as a dead icon behind a dialog, so the tray starts a
/// new copy of itself. A copy that was itself started after a crash, and fails again soon, is not restarted: that would loop. A crash in native
/// code raises nothing here at all: <see cref="NativeCrashRestart"/> is for that one.</summary>
internal static class CrashPolicy
{
    /// <summary>The argument a copy started after a crash is given.</summary>
    internal const string RestartArgument = "--after-crash";

    /// <summary>How long a copy started after a crash must run before a crash of its own is restarted again.</summary>
    internal static readonly TimeSpan Steady = TimeSpan.FromMinutes(10);

    private static volatile bool quitting;

    /// <summary>What Windows was asked to do after a crash, withdrawn when the person quits; <c>null</c> in a developer tool.</summary>
    internal static NativeCrashRestart? NativeRestart { get; set; }

    /// <summary>Whether the person has asked to quit: an error that ends the process after that is not one to recover from.</summary>
    internal static bool Quitting
    {
        get => quitting;
        set
        {
            quitting = value;
            if (value)
            {
                // Quitting can itself crash in native code, and an app that was asked to leave must not come back.
                NativeRestart?.Withdraw();
            }
        }
    }

    /// <summary>Restart, unless the person is quitting or this copy was started after a crash and has not yet run for <see cref="Steady"/>.</summary>
    internal static CrashResponse Decide(bool startedAfterCrash, TimeSpan uptime, bool quitting) =>
        quitting || (startedAfterCrash && uptime < Steady) ? CrashResponse.ShowDialog : CrashResponse.Restart;

    /// <summary>The log's words for a crash: which version, how long it had run, whether it came from the finalizer thread (where it ends the
    /// process whatever the app does, and which only Windows' event log would otherwise tell), and then the exception with its stack.</summary>
    internal static string Describe(string? exception, TimeSpan uptime, string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        bool onFinalizer = exception?.Contains("System.GC.RunFinalizers", StringComparison.Ordinal) == true;
        string ran = TimeSpan.FromSeconds(Math.Floor(uptime.TotalSeconds)).ToString("c", CultureInfo.InvariantCulture);
        string where = onFinalizer ? "on the finalizer thread" : "not on the finalizer thread";
        return $"version {version}, up {ran}, {where}: {exception ?? "an exception with no details"}";
    }
}

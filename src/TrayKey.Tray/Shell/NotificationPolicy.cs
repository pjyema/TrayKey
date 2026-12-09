// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Shell;

/// <summary>Decides when a problem is worth a balloon: once per cause, then again only after a back-off that doubles each time, from ten minutes up
/// to six hours. A problem that goes away and comes back is not new information every time: an analysis that fails, recovers and fails
/// again once a minute would otherwise put a balloon on the screen every minute (everything held back still goes to the log). There is no
/// "recovered" call, on purpose: a cause that comes back stays inside its back-off, so flapping cannot get round it. After an hour of
/// quiet past its back-off it counts as a new problem and starts again at ten minutes. All on the UI thread, so nothing is locked.</summary>
internal sealed class NotificationPolicy
{
    private static readonly TimeSpan FirstBackOff = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LongestBackOff = TimeSpan.FromHours(6);
    private static readonly TimeSpan QuietBeforeANewProblem = TimeSpan.FromHours(1);

    private readonly Dictionary<string, (DateTimeOffset NextAllowed, TimeSpan NextBackOff)> causes = [];

    /// <summary>Whether to notify about <paramref name="cause"/> now. Saying yes starts its back-off.</summary>
    public bool ShouldNotify(string cause, DateTimeOffset now)
    {
        TimeSpan backOff = FirstBackOff;
        if (causes.TryGetValue(cause, out var state))
        {
            if (now < state.NextAllowed)
            {
                return false;
            }

            if (now - state.NextAllowed < QuietBeforeANewProblem)
            {
                backOff = state.NextBackOff;
            }
        }

        causes[cause] = (now + backOff, TimeSpan.FromTicks(Math.Min((backOff * 2).Ticks, LongestBackOff.Ticks)));
        return true;
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>When the next automatic look for a newer version is due: once about a minute after the app starts, then no more than once in 24 hours.
/// A start soon after a look waits out the rest of the day instead of asking again. Pure, so it is tested without a clock or a timer.</summary>
internal static class UpdateSchedule
{
    /// <summary>After a start the app has other things to do first, and a person who starts it often must not be asked about every time.</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    /// <summary>How long to wait from <paramref name="now"/>: a minute if no look has been made, else what is left of the day since the last one, and
    /// never less than a minute. A last look that lies in the future (the clock was set back) counts as made now.</summary>
    public static TimeSpan DelayUntilNext(DateTimeOffset now, DateTimeOffset? lastCheck)
    {
        if (lastCheck is not { } last)
        {
            return FirstDelay;
        }

        TimeSpan left = last + Interval - now;
        return left < FirstDelay ? FirstDelay : left > Interval ? Interval : left;
    }
}

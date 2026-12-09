// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TestSupport;

/// <summary>
/// A clock that never ticks by itself. It records the timers the code under test asks for, and fires
/// them when the test says so - which is how a restart that waits 300 ms is tested without waiting.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider, IDisposable
{
    private readonly Lock gate = new();
    private readonly List<ManualTimer> timers = [];
    private readonly SemaphoreSlim created = new(0);

    /// <summary>How long each timer asked to wait, in the order they were made.</summary>
    public IReadOnlyList<TimeSpan> Delays
    {
        get
        {
            lock (gate)
            {
                return [.. timers.Select(t => t.DueTime)];
            }
        }
    }

    /// <summary>How many timers are still waiting: neither fired nor disposed.</summary>
    public int Waiting
    {
        get
        {
            lock (gate)
            {
                return timers.Count(t => !t.IsDone);
            }
        }
    }

    /// <summary>
    /// Completes when another timer has been asked for, and fails the test if none is. Code that starts
    /// its timers on the thread pool has not made one yet when the test's next line runs, so a test waits
    /// for it rather than assuming.
    /// </summary>
    public async Task NextTimerAsync() =>
        Assert.True(
            await created.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
            "No timer was asked for.");

    /// <summary>Fires every timer that has not fired and has not been cancelled.</summary>
    public void FireAll()
    {
        ManualTimer[] all;
        lock (gate)
        {
            all = [.. timers];
        }

        foreach (ManualTimer timer in all)
        {
            timer.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state, dueTime);
        lock (gate)
        {
            timers.Add(timer);
        }

        created.Release();
        return timer;
    }

    public void Dispose() => created.Dispose();

    private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        private volatile bool done;

        public TimeSpan DueTime { get; private set; } = dueTime;

        public bool IsDone => done;

        public void Fire()
        {
            if (done)
            {
                return;
            }

            done = true;
            callback(state);
        }

        public bool Change(TimeSpan newDueTime, TimeSpan newPeriod)
        {
            DueTime = newDueTime;
            return true;
        }

        public void Dispose() => done = true;

        public ValueTask DisposeAsync()
        {
            done = true;
            return ValueTask.CompletedTask;
        }
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Animation;

/// <summary>
/// Ticks from a thread that waits on the display (<see cref="IFrameWaiter"/>) and posts each frame to the UI thread. The thread exists only while
/// the source runs: each <see cref="Start"/> makes a new run with its own stop event and pending flag and a thread named "frame clock", and
/// <see cref="Stop"/> signals that run's event and lets go of it without waiting. A tick that arrives while the one before is still waiting for
/// the UI thread is counted and dropped, never queued, and the flag clears only after the frame, so posted frames cannot starve the paints.
/// </summary>
internal sealed class ThreadedFrameSource : IFrameSource
{
    private const uint WaitMilliseconds = 100;
    private const int BackoffMilliseconds = 100;
    private static readonly TimeSpan EnergySaverCheckEvery = TimeSpan.FromSeconds(1);

    private readonly IFrameWaiter waiter;
    private readonly Action frame;
    private readonly Func<bool> energySaver;
    private readonly TimeProvider time;
    private readonly FrameWindow window;
    private readonly Lock boostGate = new();
    private Run? run;
    private Thread? thread;
    private int generation;
    private long coalesced;
    private int boosted;

    /// <param name="waiter">What the thread waits on.</param>
    /// <param name="frame">Runs on the UI thread, for each frame.</param>
    /// <param name="energySaver">Whether Windows' energy saver is on (default: asks Windows); a tool may say it is, to see its figures.</param>
    /// <param name="time">The clock the pacing reads, which a test steps.</param>
    public ThreadedFrameSource(IFrameWaiter waiter, Action frame, Func<bool>? energySaver = null, TimeProvider? time = null)
    {
        this.waiter = waiter;
        this.frame = frame;
        this.energySaver = energySaver ?? EnergySaver.IsOn;
        this.time = time ?? TimeProvider.System;
        window = new FrameWindow(OnPosted);
    }

    public string Name => waiter.Name;

    public bool IsRunning => run is not null;

    public long CoalescedTicks => Interlocked.Read(ref coalesced);

    public bool HasThread => thread is { IsAlive: true };

    public bool Boosted => Volatile.Read(ref boosted) != 0;

    public void Start()
    {
        if (run is not null)
        {
            return;
        }

        var started = new Run(++generation, window.Handle);
        lock (boostGate)
        {
            run = started;
        }

        thread = new Thread(() => Loop(started)) { IsBackground = true, Name = "frame clock" };
        thread.Start();
    }

    public void Stop()
    {
        if (run is not { } stopping)
        {
            return;
        }

        lock (boostGate)
        {
            run = null;
        }

        _ = stopping.Stop.Set();
    }

    public void Dispose()
    {
        Stop();
        _ = thread?.Join(500);
        window.Dispose();
    }

    private void OnPosted(int posted)
    {
        if (run is not { } current || current.Generation != posted)
        {
            return;      // from a run that has been stopped: its frame is not wanted
        }

        try
        {
            frame();
        }
        finally
        {
            Volatile.Write(ref current.Pending, 0);
        }
    }

    private void Loop(Run current)
    {
        var pacing = new FramePacing();
        pacing.EnergySaver = energySaver();
        SetBoost(!pacing.EnergySaver);
        long origin = time.GetTimestamp();
        TimeSpan nextCheck = EnergySaverCheckEvery;
        try
        {
            while (true)
            {
                FrameWait result = waiter.Wait(current.Stop.SafeWaitHandle, WaitMilliseconds);
                if (current.Stop.WaitOne(0))
                {
                    break;       // whatever the wait said
                }

                if (result == FrameWait.Backoff)
                {
                    if (current.Stop.WaitOne(BackoffMilliseconds))
                    {
                        break;
                    }

                    continue;
                }

                if (result == FrameWait.Timeout)
                {
                    continue;
                }

                TimeSpan now = time.GetElapsedTime(origin);
                if (now >= nextCheck)
                {
                    nextCheck = now + EnergySaverCheckEvery;
                    pacing.EnergySaver = energySaver();
                    SetBoost(!pacing.EnergySaver);
                }

                if (!pacing.Due(now))
                {
                    continue;
                }

                if (Interlocked.CompareExchange(ref current.Pending, 1, 0) == 0)
                {
                    _ = User32.PostMessage(current.Window, FrameWindow.FrameMessage, current.Generation, IntPtr.Zero);
                }
                else
                {
                    _ = Interlocked.Increment(ref coalesced);
                }
            }
        }
        finally
        {
            WithdrawBoost(current);
            current.Dispose();       // the thread is the last to use the event: it ends only once the event is signalled
        }
    }

    /// <summary>Asks the waiter for the high rate, or withdraws the ask, only when that is a change: always paired.</summary>
    private void SetBoost(bool on)
    {
        lock (boostGate)
        {
            ChangeBoost(on);
        }
    }

    /// <summary>A run that has ended lets go of the boost, unless another has started since: the display has been asked for the high rate for the
    /// new run already (or will be, by its thread), and withdrawing it now would leave that run at the low rate until its next check, a second on.
    /// Under the lock that <see cref="Start"/> and <see cref="Stop"/> take, a run that ends and one that starts cannot cross.</summary>
    private void WithdrawBoost(Run ending)
    {
        lock (boostGate)
        {
            if (run is null || ReferenceEquals(run, ending))
            {
                ChangeBoost(false);
            }
        }
    }

    private void ChangeBoost(bool on)
    {
        if (waiter.CanBoost && Interlocked.Exchange(ref boosted, on ? 1 : 0) != (on ? 1 : 0))
        {
            waiter.Boost(on);
        }
    }

    /// <summary>One start of the source: what its thread and the window's handler share.</summary>
    private sealed class Run(int generation, IntPtr window) : IDisposable
    {
        public readonly ManualResetEvent Stop = new(false);
        public readonly int Generation = generation;
        public readonly IntPtr Window = window;
        public int Pending;

        public void Dispose() => Stop.Dispose();
    }
}

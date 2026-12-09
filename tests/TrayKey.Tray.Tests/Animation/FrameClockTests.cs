// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The one clock the panel's motion runs on: it runs only while its window is on screen and something moves, and it stops
/// itself (M6). Stepped by hand with <see cref="FrameClock.TickForTest"/> on a <see cref="ManualFrameSource"/>, so that what the tests see is
/// the clock's own decisions; the last tests use a source that ticks from a thread of its own.
/// </summary>
[Collection(WindowsCollection.Name)]
public class FrameClockTests
{
    private sealed class View(params bool[] answers) : IAnimated
    {
        private readonly Queue<bool> answers = new(answers);

        public int Steps { get; private set; }

        public TimeSpan LastNow { get; private set; }

        public HashSet<int> Threads { get; } = [];

        public bool Step(TimeSpan now)
        {
            Steps++;
            LastNow = now;
            _ = Threads.Add(Environment.CurrentManagedThreadId);
            return answers.Count > 0 && answers.Dequeue();
        }
    }

    /// <summary>A waiter that gives <paramref name="ticks"/> ticks at once, 120 Hz apart on a stepped clock, and then only timeouts.</summary>
    private sealed class BurstWaiter(SteppedTime time, int ticks) : IFrameWaiter
    {
        private int given;

        public ManualResetEventSlim AllGiven { get; } = new();

        public string Name => "burst";

        public bool CanBoost => false;

        public FrameWait Wait(SafeWaitHandle stop, uint milliseconds)
        {
            if (given < ticks)
            {
                given++;
                time.Advance(TimeSpan.FromSeconds(1.0 / 120));
                return FrameWait.Tick;
            }

            AllGiven.Set();
            Thread.Sleep(5);
            return FrameWait.Timeout;
        }

        public void Boost(bool on)
        {
            // nothing to ask for
        }
    }

    /// <summary>A waiter that can ask for a boost and whose first wait does not end until the test says: the thread of a run that has been stopped
    /// is held in its wait while another run starts. Every boost it was asked for or told to withdraw is kept, in order.</summary>
    private sealed class HeldWaiter : IFrameWaiter
    {
        private readonly Lock gate = new();
        private readonly List<bool> boosts = [];
        private int waits;

        public ManualResetEventSlim FirstWaitEntered { get; } = new();

        public ManualResetEventSlim SecondWaitEntered { get; } = new();

        public ManualResetEventSlim ReleaseFirstWait { get; } = new();

        public IReadOnlyList<bool> Boosts
        {
            get
            {
                lock (gate)
                {
                    return [.. boosts];
                }
            }
        }

        public string Name => "held";

        public bool CanBoost => true;

        public FrameWait Wait(SafeWaitHandle stop, uint milliseconds)
        {
            int which = Interlocked.Increment(ref waits);
            if (which == 1)
            {
                FirstWaitEntered.Set();
                _ = ReleaseFirstWait.Wait(TimeSpan.FromSeconds(10));
            }
            else
            {
                SecondWaitEntered.Set();
                Thread.Sleep(5);
            }

            return FrameWait.Timeout;
        }

        public void Boost(bool on)
        {
            lock (gate)
            {
                boosts.Add(on);
            }
        }
    }

    private static Form Host(bool shown)
    {
        var form = new Form
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        if (shown)
        {
            form.Show();
        }

        return form;
    }

    [Fact]
    public void ItDoesNotRun_WhileItsHostIsHidden()
    {
        using Form host = Host(shown: false);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true));

        clock.Wake();

        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void ItRuns_WhenAskedWhileItsHostIsShown_AndStopsWhenToldTo()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true));

        clock.Wake();
        Assert.True(clock.IsRunning);

        clock.Stop();
        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void WithNothingToMove_ItDoesNotStart()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());

        clock.Wake();

        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void ItStopsItself_WhenEveryViewIsStill_AndWakeStartsItAgain()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        var view = new View(true, true, false, true);
        clock.Register(view);

        clock.Wake();
        clock.TickForTest();
        clock.TickForTest();
        Assert.True(clock.IsRunning, "still moving");

        clock.TickForTest();       // the view says it has arrived
        Assert.False(clock.IsRunning, "and the clock stops itself");
        Assert.Equal(3, view.Steps);

        clock.Wake();              // something new to move
        Assert.True(clock.IsRunning);
        clock.TickForTest();
        Assert.True(clock.IsRunning);
    }

    [Fact]
    public void EveryViewIsStepped_EvenWhenTheFirstIsStill()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        var still = new View(false);
        var moving = new View(true);
        clock.Register(still);
        clock.Register(moving);

        clock.Wake();
        clock.TickForTest();

        Assert.Equal(1, moving.Steps);
        Assert.True(clock.IsRunning, "one view is still moving");
    }

    [Fact]
    public void ItStops_WhenTheHostWentAwayDuringAFrame()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true, true));
        clock.Wake();

        host.Hide();
        clock.TickForTest();

        Assert.False(clock.IsRunning);
    }

    [Fact]
    public void TimeIsWhatTheProviderSays_NotTheNumberOfTicks()
    {
        using Form host = Host(shown: true);
        var time = new SteppedTime();
        using var clock = new FrameClock(host, time);
        var view = new View(true, true, true);
        clock.Register(view);
        clock.Wake();

        time.Advance(TimeSpan.FromMilliseconds(500));
        clock.TickForTest();
        Assert.Equal(TimeSpan.FromMilliseconds(500), view.LastNow);

        time.Advance(TimeSpan.FromMilliseconds(40));
        clock.TickForTest();
        Assert.Equal(TimeSpan.FromMilliseconds(540), view.LastNow);       // a late frame is a bigger step, not a missed one
        Assert.Equal(TimeSpan.FromMilliseconds(540), clock.Now);
    }

    [Fact]
    public void ItCountsTheFramesItStepped()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true, true, true, false));
        clock.Wake();

        for (int i = 0; i < 4; i++)
        {
            clock.TickForTest();
        }

        Assert.Equal(4, clock.Frames);
    }

    [Fact]
    public void WithTimings_EveryTickAndEveryViewIsTimed_AndTheGapBetweenTicksFromTheSecondTick()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true, true));
        var timings = new FrameTimings();
        clock.Timings = timings;

        clock.TickForTest();
        clock.TickForTest();

        Dictionary<string, int> counts = timings.Summary().ToDictionary(slot => slot.What, slot => slot.Count);
        Assert.Equal(2, counts["Tick"]);
        Assert.Equal(2, counts["View.Step"]);       // a view's slot is its type's name and ".Step"
        Assert.Equal(1, counts["frame interval"]);
    }

    [Fact]
    public void AfterTheClockStopsAndStartsAgain_TheGapIsNotCountedAsAFrameInterval()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true, true));
        var timings = new FrameTimings();
        clock.Timings = timings;

        clock.TickForTest();
        clock.Stop();
        clock.Wake();
        clock.TickForTest();

        Assert.DoesNotContain(timings.Summary(), slot => slot.What == "frame interval");
    }

    [Fact]
    public void WithoutTimings_NothingIsRecorded_AndTheFramesStillCount()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host, frameSource: new ManualFrameSource());
        clock.Register(new View(true));
        var timings = new FrameTimings();
        clock.Timings = timings;
        clock.Timings = null;

        clock.TickForTest();

        Assert.Empty(timings.Summary());
        Assert.Equal(1, clock.Frames);
    }

    [Fact]
    public void AFrameIsNeverQueuedTwice()
    {
        using Form host = Host(shown: true);
        var time = new SteppedTime();
        var waiter = new BurstWaiter(time, 100);
        FrameClock? clock = null;
        clock = new FrameClock(host, frameSource: new ThreadedFrameSource(waiter, () => clock!.TickForTest(), () => false, time));
        using FrameClock owned = clock;
        owned.Register(new View(Enumerable.Repeat(true, 20).ToArray()));

        owned.Wake();
        Assert.True(waiter.AllGiven.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken), "the waiter gave its hundred ticks");

        Assert.Equal(0, owned.Frames);       // nothing pumped messages: the first tick is posted, the others find it waiting
        Application.DoEvents();
        Assert.Equal(1, owned.Frames);
        Assert.True(owned.CoalescedTicks >= 98, $"{owned.CoalescedTicks} ticks were dropped");
    }

    [Fact]
    public void TheRealClock_StepsOnTheUiThread_AndItsThreadEndsWhenStopped()
    {
        using Form host = Host(shown: true);
        using var clock = new FrameClock(host);
        var view = new View(Enumerable.Repeat(true, 500).ToArray());
        clock.Register(view);

        clock.Wake();
        Assert.True(clock.HasThreadForTest);
        var waited = Stopwatch.StartNew();
        while (clock.Frames < 3 && waited.ElapsedMilliseconds < 1000)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }

        Assert.True(clock.Frames >= 3, $"{clock.Frames} frames in a second, from the {clock.SourceName}");
        Assert.Equal([Environment.CurrentManagedThreadId], view.Threads);

        clock.Stop();
        Assert.False(clock.IsRunning);
        waited.Restart();
        while (clock.HasThreadForTest && waited.ElapsedMilliseconds < 500)
        {
            Thread.Sleep(5);
        }

        Assert.False(clock.HasThreadForTest, "the frame thread ended");
    }

    [Fact]
    public void ARunThatEndsAfterAnotherStarted_DoesNotTakeTheBoostAwayFromIt()
    {
        var waiter = new HeldWaiter();
        using var held = new ThreadedFrameSource(waiter, () => { }, () => false);

        held.Start();
        Assert.True(waiter.FirstWaitEntered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        held.Stop();                                  // its thread is still in its wait: it has not seen the stop yet
        held.Start();
        Assert.True(waiter.SecondWaitEntered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        waiter.ReleaseFirstWait.Set();                 // now the first run ends, while the second is the current one
        Thread.Sleep(300);

        Assert.Equal([true], waiter.Boosts);          // asked once, and not withdrawn from under the second run
        Assert.True(held.Boosted);

        held.Stop();
        Thread.Sleep(300);
        Assert.Equal([true, false], waiter.Boosts);   // the last run to end lets it go
        Assert.False(held.Boosted);
    }

    [Fact]
    public void AHiddenClock_HasNoThread()
    {
        using Form hidden = Host(shown: false);
        using var clock = new FrameClock(hidden);
        clock.Register(new View(true));

        clock.Wake();

        Assert.False(clock.HasThreadForTest);
    }
}

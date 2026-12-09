// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Tray.Tools;

namespace TrayKey.Tray.Animation;

/// <summary>The panel's one animation clock. It ticks only while its host is on screen and some view says it is still moving, and it stops itself:
/// a panel that is hidden, or showing nothing that moves, has no thread or timer running at all. What ticks it is an <see cref="IFrameSource"/>:
/// in the app, the display's own compositor, a frame for each one it composes (120 a second on a 120 Hz display; a WinForms timer would give
/// about 32 ms), stepped on the UI thread; in a test given a stepped time, a flag, with <see cref="TickForTest"/> taking the frames. A view
/// computes its motion from the time that really passed (<see cref="Now"/>), never by counting ticks, so the display's rate changes how smooth
/// the motion is and nothing else. UI thread only; a frame never lays anything out.</summary>
internal sealed class FrameClock : IDisposable
{
    private readonly Control host;
    private readonly TimeProvider time;
    private readonly long origin;
    private readonly List<IAnimated> views = [];
    private readonly IFrameSource source;
    private string[] stepNames = [];
    private FrameTimings? timings;
    private long lastTickStart;

    /// <param name="host">The control whose visibility decides whether the clock may run.</param>
    /// <param name="timeProvider">The clock's time: the system's, unless a test steps it (and then no thread ticks it).</param>
    /// <param name="frameSource">What ticks the clock: by default the best one this Windows has, or a manual one when a time is given.</param>
    public FrameClock(Control host, TimeProvider? timeProvider = null, IFrameSource? frameSource = null)
    {
        this.host = host;
        time = timeProvider ?? TimeProvider.System;
        origin = time.GetTimestamp();
        source = frameSource ?? (timeProvider is null ? FrameSources.Best(Tick) : new ManualFrameSource());
    }

    /// <summary>Time since the clock was made: the "now" every view is stepped with.</summary>
    public TimeSpan Now => time.GetElapsedTime(origin);

    public bool IsRunning => source.IsRunning;

    /// <summary>What ticks the clock, for the motion tool.</summary>
    public string SourceName => source.Name;

    /// <summary>Ticks dropped because the frame before had not been stepped yet, for the motion tool.</summary>
    public long CoalescedTicks => source.CoalescedTicks;

    /// <summary>Whether the display's high refresh rate is being asked for, for the motion tool.</summary>
    internal bool Boosted => source.Boosted;

    /// <summary>Whether a thread of the clock's own exists: it does only while the clock runs.</summary>
    internal bool HasThreadForTest => source.HasThread;

    /// <summary>How many frames have been stepped, for the motion tool's frames-a-second.</summary>
    public long Frames { get; private set; }

    /// <summary>Where the clock writes what each tick, each view's step and the time between ticks cost, for the motion tool; null in the
    /// app, so a frame costs one null check more.</summary>
    internal FrameTimings? Timings
    {
        get => timings;
        set
        {
            timings = value;
            lastTickStart = 0;       // the first tick after a change has no tick before it to measure from
        }
    }

    /// <summary>Adds a view to be stepped. It does not start the clock: <see cref="Wake"/> does.</summary>
    public void Register(IAnimated view) => views.Add(view);

    /// <summary>Starts the clock if the host is on screen and it is not already running. Safe to call as often as a view likes.</summary>
    public void Wake()
    {
        if (!source.IsRunning && host.Visible && views.Count > 0)
        {
            lastTickStart = 0;       // the time the clock stood still is not a frame interval
            source.Start();
        }
    }

    public void Stop() => source.Stop();

    /// <summary>Takes one frame without the source, so that tests step the clock by hand.</summary>
    internal void TickForTest() => Tick();

    private void Tick()
    {
        TimeSpan now = Now;
        bool moving = false;
        if (timings is null)
        {
            foreach (IAnimated view in views)
            {
                moving |= view.Step(now);       // every view steps: not "any", which would stop at the first that is
            }
        }
        else
        {
            moving = StepTimed(now, timings);
        }

        Frames++;
        if (!moving || !host.Visible)
        {
            source.Stop();
        }
    }

    private bool StepTimed(TimeSpan now, FrameTimings sink)
    {
        if (stepNames.Length != views.Count)
        {
            stepNames = [.. views.Select(view => $"{view.GetType().Name}.Step")];       // made once, the first time anything is timed
        }

        long start = Stopwatch.GetTimestamp();
        if (lastTickStart != 0)
        {
            sink.Add("frame interval", lastTickStart);
        }

        lastTickStart = start;
        bool moving = false;
        for (int i = 0; i < views.Count; i++)
        {
            long viewStart = Stopwatch.GetTimestamp();
            moving |= views[i].Step(now);
            sink.Add(stepNames[i], viewStart);
        }

        sink.Add("Tick", start);
        return moving;
    }

    public void Dispose() => source.Dispose();
}

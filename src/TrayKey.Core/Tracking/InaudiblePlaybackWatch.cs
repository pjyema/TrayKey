// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;
using TrayKey.Core.Media;

namespace TrayKey.Core.Tracking;

/// <summary>Notices a player that says it is playing while no sound reaches the capture, and says which one. From loopback, a player sending its
/// sound to another output, one in exclusive mode and one playing protected audio all look the same: a media session that says
/// <i>playing</i>, and silence.</summary>
/// <remarks>
/// It looks when a session starts playing or starts another track. Sound within <see cref="DefaultGrace"/> ends the look; none, and the
/// player is reported through <see cref="Changed"/> (raised on the thread pool). Sound, a pause or the session going away clears the
/// report. The grace is longer than a player takes to start sounding after it says it plays, streaming included. Idle costs nothing: the
/// one timer runs only between a player starting and the first sound after it, and the rest waits on the buffer. Once a player has been
/// heard it is not watched again until it starts playing or starts another track, because watching all the time would mean a timer
/// whenever the buffer is quiet, which idle must not have.
/// </remarks>
public sealed class InaudiblePlaybackWatch : IDisposable
{
    /// <summary>How long a playing session may go unheard before it is reported.</summary>
    public static readonly TimeSpan DefaultGrace = TimeSpan.FromSeconds(8);

    private readonly IMediaSessionSource source;
    private readonly ListeningBuffer buffer;
    private readonly Func<long> clock;
    private readonly TimeProvider timers;
    private readonly TimeSpan grace;
    private readonly Lock gate = new();

    private MediaSessionState? state;
    private NowPlaying? unheard;
    private CancellationTokenSource? look;
    private Task lookSound = Task.CompletedTask;
    private long generation;
    private bool disposed;

    /// <param name="source">The media sessions, as <see cref="TrackFollower"/> follows them.</param>
    /// <param name="buffer">Where captured sound arrives.</param>
    /// <param name="clock">The clock the buffer's writer uses; <see cref="Environment.TickCount64"/> by default.</param>
    /// <param name="timers">Where the grace timer comes from; tests pass a fake one.</param>
    /// <param name="grace">How long a playing session may go unheard; <see cref="DefaultGrace"/> by default.</param>
    public InaudiblePlaybackWatch(
        IMediaSessionSource source, ListeningBuffer buffer, Func<long>? clock = null, TimeProvider? timers = null, TimeSpan? grace = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(buffer);
        this.source = source;
        this.buffer = buffer;
        this.clock = clock ?? (() => Environment.TickCount64);
        this.timers = timers ?? TimeProvider.System;
        this.grace = grace ?? DefaultGrace;
        source.StateChanged += OnStateChanged;
    }

    /// <summary>The track of the player that is playing unheard, or <c>null</c> when there is none.</summary>
    public NowPlaying? Unheard
    {
        get
        {
            lock (gate)
            {
                return unheard;
            }
        }
    }

    /// <summary>Raised when <see cref="Unheard"/> changes: a player reported, or the report cleared (<c>null</c>).</summary>
    public event EventHandler<NowPlaying?>? Changed;

    public void Dispose()
    {
        source.StateChanged -= OnStateChanged;
        lock (gate)
        {
            disposed = true;
            StopLookingLocked();
        }
    }

    private void OnStateChanged(object? sender, MediaSessionState? next)
    {
        bool changed;
        NowPlaying? report;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            MediaSessionState? before = state;
            state = next;
            NowPlaying? was = unheard;

            if (next is not { IsPlaying: true })
            {
                // Paused, stopped or gone: silence is what it should sound like.
                StopLookingLocked();
                unheard = null;
            }
            else if (unheard is not null)
            {
                // Still unheard, and now another track: keep waiting for sound, and name what is playing.
                unheard = next.Track;
            }
            else if (before is not { IsPlaying: true } || before.Track != next.Track)
            {
                // A player started, or started another track: sound should follow within the grace.
                StartLookingLocked();
            }

            report = unheard;
            changed = report != was;
        }

        if (changed)
        {
            Changed?.Invoke(this, report);
        }
    }

    private void StartLookingLocked()
    {
        StopLookingLocked();
        var cancellation = new CancellationTokenSource();
        look = cancellation;
        long mine = ++generation;

        Task sound = buffer.WaitForSoundAsync(clock(), cancellation.Token);
        lookSound = sound;
        ITimer timer = timers.CreateTimer(_ => OnGraceOver(mine), null, grace, Timeout.InfiniteTimeSpan);
        cancellation.Token.Register(timer.Dispose);

        // Queued to the thread pool, never run inline (no ExecuteSynchronously): this runs under the lock, and a sound
        // that has already arrived completes the task at once.
        _ = sound.ContinueWith(
            task =>
            {
                if (task.IsCompletedSuccessfully)
                {
                    OnHeard(mine);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    private void StopLookingLocked()
    {
        generation++;
        look?.Cancel();
        look?.Dispose();
        look = null;
    }

    /// <summary>The grace is over and nothing was heard: the playing session is reported.</summary>
    private void OnGraceOver(long mine)
    {
        NowPlaying? report;
        lock (gate)
        {
            // Sound that arrived just before the grace ran out has a continuation queued that has not run yet: it counts.
            if (mine != generation || state is not { IsPlaying: true } || unheard is not null || lookSound.IsCompletedSuccessfully)
            {
                return;
            }

            unheard = state.Track;
            report = unheard;
        }

        Changed?.Invoke(this, report);
    }

    /// <summary>Sound arrived: the look is over, and a report, if there was one, is cleared.</summary>
    private void OnHeard(long mine)
    {
        bool cleared;
        lock (gate)
        {
            if (mine != generation)
            {
                return;
            }

            StopLookingLocked();
            cleared = unheard is not null;
            unheard = null;
        }

        if (cleared)
        {
            Changed?.Invoke(this, null);
        }
    }
}

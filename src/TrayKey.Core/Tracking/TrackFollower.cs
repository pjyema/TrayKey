// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;
using TrayKey.Core.Media;

namespace TrayKey.Core.Tracking;

/// <summary>Applies what the system's media session says to the listening buffer: a new track starts a new segment, and neither a pause nor a
/// silence inside the current track ends it. This is the reliable signal for a track change with no gap in the audio, which the buffer
/// cannot hear; the CLI and the tray both use it, so the rule exists once. It only adds information: with no media session the buffer's
/// own silence and gap rules apply. Events from the source arrive on any thread; this serialises them.</summary>
public sealed class TrackFollower : IDisposable
{
    private readonly IMediaSessionSource source;
    private readonly ListeningBuffer buffer;
    private readonly TrackChangeDetector detector = new();
    private readonly Lock gate = new();

    public TrackFollower(IMediaSessionSource source, ListeningBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(buffer);
        this.source = source;
        this.buffer = buffer;
        source.StateChanged += OnStateChanged;
    }

    /// <summary>The track last played, or <c>null</c> when no session has said what it is.</summary>
    public NowPlaying? Track
    {
        get
        {
            lock (gate)
            {
                return detector.Track;
            }
        }
    }

    /// <summary>Raised, on any thread, when <see cref="Track"/> changes - to another track, or to none.</summary>
    public event EventHandler<NowPlaying?>? TrackChanged;

    /// <summary>Stops following, and puts the buffer's silence and gap rules back as they were.</summary>
    public void Dispose()
    {
        source.StateChanged -= OnStateChanged;
        buffer.Continuity = TrackContinuity.None;
    }

    private void OnStateChanged(object? sender, MediaSessionState? state)
    {
        NowPlaying? before;
        NowPlaying? after;
        lock (gate)
        {
            before = detector.Track;
            bool started = detector.Observe(state);
            after = detector.Track;

            // Before the restart, so the audio that follows it is judged by the new rules.
            buffer.Continuity = detector.Continuity;
            if (started)
            {
                buffer.StartNewSegment(SegmentCause.TrackChange);
            }
        }

        if (before != after)
        {
            TrackChanged?.Invoke(this, after);
        }
    }
}

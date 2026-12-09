// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.App;

/// <summary>
/// Runs the listening pipeline for the tray: supervised capture into a buffer, and a background loop that calls
/// <see cref="LiveAnalyzer.Analyze"/> on the schedule each reading asks for. The loop sleeps on a timer while music plays and on the
/// buffer while nothing does (<see cref="LiveAnalyzer.WaitUntilDueAsync"/>), so no timer runs and the first audible sound wakes it. Events
/// are raised on a thread-pool thread and the UI marshals them itself. A second loop, for the live notes (<see cref="FollowsNotesLive"/>),
/// runs only while the panel wants it, with a profiler of its own (a profiler is not thread-safe, and the analyzer's is in use on the first loop).
/// </summary>
internal sealed class ListenerHost : IAsyncDisposable
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FailureRetryDelay = TimeSpan.FromSeconds(10);

    private readonly IDiagnosticLog log;
    private readonly ListeningBuffer buffer;
    private readonly CaptureSupervisor supervisor;
    private readonly LiveAnalyzer analyzer;
    private readonly Func<IPitchProfiler>? liveNotesProfiler;
    private CancellationTokenSource? loopCancellation;
    private Task? loop;
    private readonly LoopSlot notesLoop = new();
    private bool followsNotesLive;
    private readonly InterruptibleWait sleep = new();

    // Start, pause and the source switch change the loop and the media-session fields after awaits; each decides what is wanted when its turn comes.
    private readonly SemaphoreSlim turn = new(1, 1);
    private IMediaSessionSource? mediaSessions;
    private TrackFollower? trackFollower;
    private InaudiblePlaybackWatch? unheardWatch;
    private readonly Func<IMediaSessionSource> mediaSessionSource;

    /// <summary>The pipeline for one listener; <paramref name="liveNotesProfiler"/> makes the profiler the live notes measure with (each
    /// run of the live loop takes a new one), or is <c>null</c> for none. A test gives <paramref name="makeSupervisor"/> a capture with a fake
    /// session and <paramref name="makeMediaSessionSource"/> a fake source of media sessions.</summary>
    public ListenerHost(
        IKeyDetector? keyDetector, ITempoDetector tempoDetector, int sampleRate, double windowSeconds, IDiagnosticLog log,
        IPitchProfiler? pitchProfiler = null, Func<IPitchProfiler>? liveNotesProfiler = null,
        Func<ListeningBuffer, CaptureSupervisor>? makeSupervisor = null, Func<IMediaSessionSource>? makeMediaSessionSource = null)
    {
        this.liveNotesProfiler = liveNotesProfiler;
        this.log = log;
        mediaSessionSource = makeMediaSessionSource ?? (() => new MediaSessionWatcher());
        buffer = new ListeningBuffer(sampleRate, windowSeconds);
        supervisor = makeSupervisor?.Invoke(buffer) ?? new CaptureSupervisor(buffer, log);
        supervisor.StatusChanged += (_, status) => CaptureStatusChanged?.Invoke(this, status);
        analyzer = new LiveAnalyzer(buffer, keyDetector, tempoDetector, pitchProfiler: pitchProfiler);
    }

    public LivePulse OpenPulse(IBeatFollower follower) => new(buffer, follower, new LivePulseOptions { MaxSecondsPerAdvance = 0.5 });

    public event EventHandler<ListeningReading>? ReadingAvailable;

    public event EventHandler<CaptureStatus>? CaptureStatusChanged;

    public event EventHandler<Exception>? AnalysisFailed;

    /// <summary>A media session announced another track, or none. The title and artist go to the UI and stay in memory; they are never
    /// logged.</summary>
    public event EventHandler<NowPlaying?>? TrackChanged;

    /// <summary>A player says it is playing and nothing is heard, or that is over (<c>null</c>): exclusive mode, protected audio or
    /// another output.</summary>
    public event EventHandler<NowPlaying?>? UnheardPlayerChanged;

    /// <summary>The notes of the last three seconds of music, when they change: a profile, or <c>null</c> when there are none to hear any
    /// more. Only while <see cref="FollowsNotesLive"/> is on.</summary>
    public event EventHandler<PitchProfile?>? NotesHeard;

    public bool FollowsMediaSessions => trackFollower is not null;

    /// <summary>What is listened to: this PC's sound, or the microphone. Pausing and resuming keep it; the app starts on this PC.</summary>
    public AudioSource Source => supervisor.Source;

    /// <summary>The level of the last second the microphone delivered, as it arrived, or <c>null</c> when it is not the microphone that is
    /// captured.</summary>
    public InputLevel? InputLevel => supervisor.Level;

    /// <summary>Whether readings carry the notes heard: on only while the panel is on screen with its notes view showing, so a hidden
    /// panel costs no extra analysis.</summary>
    public bool ProfilesPitch
    {
        get => analyzer.ProfilesPitch;
        set => analyzer.ProfilesPitch = value;
    }

    /// <summary>Whether the live notes are followed: on only while the panel is on screen, its notes view is showing and motion is allowed. The
    /// loop runs while this is on <i>and</i> listening is, and while nothing plays it sleeps on the audio and starts no timer.</summary>
    public bool FollowsNotesLive
    {
        get => followsNotesLive;
        set
        {
            if (followsNotesLive == value)
            {
                return;
            }

            followsNotesLive = value;
            UpdateLiveNotes();
        }
    }

    /// <summary>Ends the wait for the next analysis, so one happens now: for when someone opens the panel and should see the notes at once, not up
    /// to five seconds on. If an analysis is running as this is called another follows it, since the running one may have started before
    /// whatever this is for; one extra reading is harmless, since the trackers weigh evidence by time and not by count.</summary>
    public void AnalyzeSoon() => sleep.Interrupt();

    public async Task StartAsync()
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await StartCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }
    }

    public async Task PauseAsync()
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await PauseCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }
    }

    private async Task StartCoreAsync()
    {
        if (loop is not null)
        {
            return;
        }

        await supervisor.StartAsync().ConfigureAwait(false);
        if (supervisor.Source == AudioSource.ThisPc)
        {
            await FollowMediaSessionsAsync().ConfigureAwait(false);
        }

        loopCancellation = new CancellationTokenSource();
        loop = Task.Run(() => RunAsync(loopCancellation.Token));
        UpdateLiveNotes();
    }

    private async Task PauseCoreAsync()
    {
        if (loop is null || loopCancellation is null)
        {
            return;
        }

        await loopCancellation.CancelAsync().ConfigureAwait(false);
        try
        {
            await loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The expected way out.
        }

        loopCancellation.Dispose();
        loopCancellation = null;
        loop = null;
        await notesLoop.StopAsync().ConfigureAwait(false);
        StopFollowingMediaSessions();
        await supervisor.StopAsync().ConfigureAwait(false);
    }

    /// <summary>Listens to something else. On the microphone the media sessions are let go (they say what the PC plays, which is not what
    /// the room hears), and on this PC they are followed again if listening is on. Asking for the source already listened to does nothing.
    /// While listening is paused only the source changes: resuming starts it.</summary>
    public async Task SetSourceAsync(AudioSource source)
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await SetSourceCoreAsync(source).ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }
    }

    private async Task SetSourceCoreAsync(AudioSource source)
    {
        if (source == supervisor.Source)
        {
            return;
        }

        if (source == AudioSource.Microphone)
        {
            StopFollowingMediaSessions();
        }

        await supervisor.SwitchSourceAsync(source).ConfigureAwait(false);
        if (source == AudioSource.ThisPc && loop is not null)
        {
            await FollowMediaSessionsAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Listens to the device the person chose for <paramref name="source"/>, or to Windows' default one when <paramref name="deviceId"/> is
    /// <c>null</c>. If the source is the one listened to, capture moves at once; otherwise the choice waits for the source. The media sessions
    /// are not touched: they say what the PC plays, whichever output it goes to.</summary>
    public Task ChooseDeviceAsync(AudioSource source, string? deviceId) => supervisor.ChooseDeviceAsync(source, deviceId);

    /// <summary>Tries the capture again now: the person may just have allowed the microphone in Windows' settings, which a refusal does not
    /// retry by itself.</summary>
    public void RetryCapture() => supervisor.RequestRestart();

    /// <summary>A track change the audio cannot show (gapless, crossfaded) is one the media session announces; without a session the
    /// buffer's own gap and silence rules apply.</summary>
    private async Task FollowMediaSessionsAsync()
    {
        IMediaSessionSource watcher = mediaSessionSource();
        if (await watcher.StartAsync().ConfigureAwait(false))
        {
            mediaSessions = watcher;
            trackFollower = new TrackFollower(watcher, buffer);

            // What the app noticed, never what it is: the title and artist are not recorded.
            trackFollower.TrackChanged += (_, track) =>
            {
                log.Record("media", track is null ? "no session is announcing a track" : "a new track was announced");
                TrackChanged?.Invoke(this, track);
            };
            // A player that plays and cannot be heard is said so, not shown as "nothing playing" (E5). The player's name
            // is recorded, never the track.
            unheardWatch = new InaudiblePlaybackWatch(watcher, buffer);
            unheardWatch.Changed += (_, track) =>
            {
                log.Record("media", track is null
                    ? "sound again after a player went unheard"
                    : $"{PlayerNames.Of(track.SourceApp) ?? "a player"} says it is playing, but nothing is heard");
                UnheardPlayerChanged?.Invoke(this, track);
            };
            log.Record("media", "following media sessions");
        }
        else
        {
            watcher.Dispose();
            log.Record("media", "media sessions are not available; only the audio marks a new track");
        }
    }

    private void StopFollowingMediaSessions()
    {
        bool wasUnheard = unheardWatch?.Unheard is not null;
        unheardWatch?.Dispose();
        trackFollower?.Dispose();
        mediaSessions?.Dispose();
        unheardWatch = null;
        trackFollower = null;
        mediaSessions = null;

        // Paused listening hears nothing on purpose: a report from before it is over.
        if (wasUnheard)
        {
            UnheardPlayerChanged?.Invoke(this, null);
        }
    }

    private void UpdateLiveNotes() => notesLoop.Match(followsNotesLive && loop is not null && liveNotesProfiler is not null, RunLiveNotesAsync);

    /// <summary>Measures the notes of the last three seconds five times a second while music plays, and says so when they change. It owns its own
    /// profiler and reads the buffer through
    /// <see cref="ListeningBuffer.CopyRecentMusic(Span{float}, out long)"/>, which never answers a restart.</summary>
    private async Task RunLiveNotesAsync(CancellationToken cancellation)
    {
        try
        {
            var live = new LiveNotes(buffer, liveNotesProfiler!());
            await LiveNotesFeed.RunAsync(live, profile => NotesHeard?.Invoke(this, profile), cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Told to stop: the panel was hidden, or listening paused.
        }
        catch (Exception exception)
        {
            // The live notes are a courtesy: if they break, the bars are the 15 s notes, as before, and the app carries on.
            log.Record("analysis", "live notes failed", exception);
        }
    }

    public void OnSystemResumed() => supervisor.RequestRestart();

    private async Task RunAsync(CancellationToken cancellation)
    {
        await Task.Delay(StartDelay, cancellation).ConfigureAwait(false);
        while (!cancellation.IsCancellationRequested)
        {
            sleep.Acknowledge();      // a request made from here on is not answered by this analysis, and gets another
            ListeningReading reading;
            try
            {
                reading = analyzer.Analyze(Environment.TickCount64);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A tray app that dies silently is worse than one that says what broke and keeps
                // trying; the next window may well analyse fine.
                log.Record("analysis", "failed", exception);
                AnalysisFailed?.Invoke(this, exception);
                await Task.Delay(FailureRetryDelay, cancellation).ConfigureAwait(false);
                continue;
            }

            if (reading.StartedNewSegment)
            {
                log.Record("segment", $"new segment: {DescribeCause(buffer.LastSegmentCause)}");
            }

            ReadingAvailable?.Invoke(this, reading);

            // AnalyzeSoon cuts this short, or, if it came during the analysis above, skips it.
            await sleep.WaitAsync(token => analyzer.WaitUntilDueAsync(reading, Environment.TickCount64, cancellationToken: token),
                cancellation).ConfigureAwait(false);
        }
    }

    private static string DescribeCause(SegmentCause cause) => cause switch
    {
        SegmentCause.Gap => "audio stopped and resumed",
        SegmentCause.Silence => "sound after silence",
        SegmentCause.DeviceChange => "capture moved to another device",
        SegmentCause.TrackChange => "a media session announced a new track",
        _ => "asked for",
    };

    public async ValueTask DisposeAsync()
    {
        await PauseAsync().ConfigureAwait(false);
        notesLoop.Dispose();
        await supervisor.DisposeAsync().ConfigureAwait(false);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Windows.Foundation;
using Windows.Media.Control;

namespace TrayKey.Audio;

/// <summary>Reads what is playing from Windows' media sessions (the transport controls behind the volume flyout) and reports it as a
/// <see cref="MediaSessionState"/>.</summary>
/// <remarks>
/// It only chooses which session to follow and reads its title, artist and playing state; what a change <i>means</i> is decided in Core by
/// <see cref="TrackChangeDetector"/>, where it can be tested without Windows. It is event-driven, so it costs nothing while idle, and
/// titles stay in memory. The session followed is the one already followed while it plays (so two players at once do not swap the track
/// back and forth); otherwise a playing session, preferring the system's current one; and when nothing plays, the last one followed, so a
/// pause is still known to be a pause.
/// <para>Whether a session plays is not read when it is wanted: Windows' call for it can end the process if it meets the player updating. It is
/// taken inside each session's own <c>PlaybackInfoChanged</c> and remembered (<see cref="SessionPlayback"/>). Nothing here may call
/// <c>GetPlaybackInfo</c> or <c>GetTimelineProperties</c> anywhere else.</para>
/// </remarks>
public sealed class MediaSessionWatcher : IMediaSessionSource
{
    private const int Attempts = 3;
    private const int RetryLimit = 5;

    // How long a session just subscribed to is left to say for itself before it is asked: a player that is starting sends several updates, and
    // a direct question must not fall among them.
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(250);

    private readonly Func<Task<GlobalSystemMediaTransportControlsSessionManager>> request;
    private readonly TimeSpan retryDelay;
    private readonly SemaphoreSlim refreshGate = new(1, 1);
    private readonly CancellationTokenSource disposing = new();
    private readonly CancellationToken stop;
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private IReadOnlyList<Watched> watched = [];
    private IReadOnlySet<string> subscribed = new HashSet<string>();   // the apps whose events were subscribed to
    private int retries;
    private string? followedApp;
    private MediaSessionState? last;
    private int dirty;
    private int sessionsChanged = 1;   // the first refresh subscribes
    private volatile bool disposed;

    public event EventHandler<MediaSessionState?>? StateChanged;

    public MediaSessionWatcher()
        : this(RequestManagerAsync, TimeSpan.FromSeconds(1))
    {
    }

    /// <summary>Takes how the manager is asked for and how long to wait between tries, so a test can make the service fail.</summary>
    internal MediaSessionWatcher(Func<Task<GlobalSystemMediaTransportControlsSessionManager>> request, TimeSpan retryDelay)
    {
        this.request = request;
        this.retryDelay = retryDelay;
        stop = disposing.Token;
    }

    private static async Task<GlobalSystemMediaTransportControlsSessionManager> RequestManagerAsync() =>
        await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

    public async Task<bool> StartAsync()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                manager = await request();
                break;
            }
            catch (Exception)
            {
                // No media-session service here (a service session, an older Windows), or it did not answer this time: it was seen
                // failing once in five runs and then answering. Not an error: after the last try the buffer's own silence and gap
                // rules carry on.
                if (attempt == Attempts || disposed)
                {
                    return false;
                }
            }

            await Task.Delay(retryDelay);
        }

        if (disposed)
        {
            // Disposed while the request or a retry wait was under way: there is nothing to subscribe a watcher that is gone to.
            return false;
        }

        manager.SessionsChanged += OnManagerChanged;
        manager.CurrentSessionChanged += OnManagerChanged;
        RequestRefresh();
        return true;
    }

    public void Dispose()
    {
        // The gate below is never released, so a second call would wait out its two seconds for nothing.
        if (disposed)
        {
            return;
        }

        disposed = true;
        disposing.Cancel();
        if (manager is not null)
        {
            manager.SessionsChanged -= OnManagerChanged;
            manager.CurrentSessionChanged -= OnManagerChanged;
        }

        // Wait for a refresh that is mid-way through subscribing, and take the gate for good so no later
        // one starts: otherwise handlers could be attached to sessions after this returns.
        refreshGate.Wait(TimeSpan.FromSeconds(2));
        Unwatch(watched);
        watched = [];
        disposing.Dispose();
    }

    private void OnManagerChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        Volatile.Write(ref sessionsChanged, 1);
        RequestRefresh();
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => RequestRefresh();

    /// <summary>Asks for a refresh. Windows sends several events for one track change, so requests collapse: one
    /// refresh runs at a time and reruns if something was asked for while it read.</summary>
    private void RequestRefresh()
    {
        Volatile.Write(ref dirty, 1);
        _ = Task.Run(DrainAsync);
    }

    private async Task DrainAsync()
    {
        if (disposed || !await refreshGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            while (!disposed && Interlocked.Exchange(ref dirty, 0) == 1)
            {
                await RefreshAsync();
            }
        }
        finally
        {
            refreshGate.Release();
        }

        // A request that arrived after the last check, while the gate was still held, found the gate
        // taken and returned; pick it up here.
        if (!disposed && Volatile.Read(ref dirty) == 1)
        {
            _ = Task.Run(DrainAsync);
        }
    }

    private async Task RefreshAsync()
    {
        // Taken before the list is read: a change that arrives while it is read sets the flag again and is met by the next
        // refresh, where taking it after the read would clear it and leave a player that appeared meanwhile unwatched.
        bool listChanged = Interlocked.Exchange(ref sessionsChanged, 0) == 1;
        MediaSessionState? state;
        try
        {
            IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions = manager!.GetSessions();

            // A player in the list that is not subscribed to is watched now even if no event said so: the list can be read as a player
            // is still starting, and nothing else would ever ask again.
            if (listChanged || !AllSubscribed(sessions.Select(s => s.SourceAppUserModelId), subscribed))
            {
                Watch(sessions);
            }

            await AskTheSilentAsync();
            Watched? followed = Choose();
            followedApp = followed?.App ?? followedApp;
            state = followed is null ? null : await ReadAsync(followed);
        }
        catch (Exception)
        {
            // A session can vanish between being listed and being read. Whatever changed next will ask for another refresh, and
            // a list that was not watched because this threw is asked for again by it.
            if (listChanged)
            {
                Volatile.Write(ref sessionsChanged, 1);
            }

            return;
        }

        if (state != last)
        {
            last = state;
            StateChanged?.Invoke(this, state);
        }
    }

    /// <summary>Asks the sessions that have said nothing since they were subscribed to, after giving them <see cref="SettleDelay"/> to do so.
    /// </summary>
    private async Task AskTheSilentAsync()
    {
        if (watched.All(w => w.Playback.Answered))
        {
            return;
        }

        await Task.Delay(SettleDelay, stop);
        foreach (Watched one in watched)
        {
            one.Playback.AskIfSilent();
        }
    }

    private Watched? Choose()
    {
        string? current = manager!.GetCurrentSession()?.SourceAppUserModelId;
        List<Watched> playing = [.. watched.Where(w => w.Playback.IsPlaying)];

        return playing.FirstOrDefault(w => w.App == followedApp)
            ?? playing.FirstOrDefault(w => w.App == current)
            ?? playing.FirstOrDefault()
            ?? watched.FirstOrDefault(w => w.App == followedApp)
            ?? watched.FirstOrDefault(w => w.App == current);
    }

    private static async Task<MediaSessionState> ReadAsync(Watched followed)
    {
        GlobalSystemMediaTransportControlsSessionMediaProperties properties = await followed.Session.TryGetMediaPropertiesAsync();
        return new MediaSessionState(
            new NowPlaying(properties.Title ?? string.Empty, properties.Artist ?? string.Empty, followed.App),
            followed.Playback.IsPlaying);
    }

    /// <summary>Whether every listed player is one whose events are subscribed to. Players are compared by their app, since a list read
    /// again holds new objects for the same players.</summary>
    internal static bool AllSubscribed(IEnumerable<string> listedApps, IReadOnlySet<string> subscribed) =>
        listedApps.All(subscribed.Contains);

    private void Watch(IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions)
    {
        // A session still listed keeps its subscription and what was heard from it: the manager hands out the same object again, and
        // subscribing it anew would mean asking its player again. What was known of an app is also kept for a new session of it.
        List<Watched> before = [.. watched];
        HashSet<string> wasPlaying = [.. before.Where(w => w.Playback.IsPlaying).Select(w => w.App)];
        List<Watched> next = [];
        HashSet<string> done = [];
        bool failed = false;
        foreach (GlobalSystemMediaTransportControlsSession session in sessions)
        {
            Watched? kept = before.Find(w => w.Subscribed && w.Session.Equals(session));
            if (kept is not null)
            {
                before.Remove(kept);
                next.Add(kept);
                done.Add(kept.App);
                continue;
            }

            try
            {
                string app = session.SourceAppUserModelId;
                var playback = new SessionPlayback(() => IsPlaying(session), wasPlaying.Contains(app));
                TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> announced = (_, _) =>
                {
                    if (!disposed)
                    {
                        // Inside the update that raised this: the one place where asking is safe.
                        playback.Announced();
                        RequestRefresh();
                    }
                };

                // Listed before it is subscribed: a session whose subscription fails is still followed, and asked.
                var one = new Watched(session, app, playback, announced);
                next.Add(one);
                session.MediaPropertiesChanged += OnSessionChanged;
                session.PlaybackInfoChanged += announced;
                one.Subscribed = true;
                done.Add(app);
            }
            catch (Exception)
            {
                // A session can vanish between being listed and being watched, or not be ready yet (Spotify was seen so as it started,
                // and the tray then heard nothing from it for the rest of the run). The others must still be watched, and this one
                // is tried again.
                failed = true;
            }
        }

        Unwatch(before);
        watched = next;
        subscribed = done;
        if (!failed)
        {
            retries = 0;
        }
        else if (retries++ < RetryLimit && !disposed)
        {
            Volatile.Write(ref sessionsChanged, 1);
            _ = Task.Run(async () =>
            {
                await Task.Delay(retryDelay);
                RequestRefresh();
            });
        }
    }

    private static bool IsPlaying(GlobalSystemMediaTransportControlsSession session) =>
        session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    private void Unwatch(IReadOnlyList<Watched> sessions)
    {
        foreach (Watched one in sessions)
        {
            try
            {
                one.Session.MediaPropertiesChanged -= OnSessionChanged;
                one.Session.PlaybackInfoChanged -= one.Announced;
            }
            catch (Exception)
            {
                // A session that has gone has nothing left to remove, and the ones after it still do. Dispose runs this too.
            }
        }
    }

    /// <summary>One listed session and the handler to take off it again.</summary>
    private sealed class Watched(
        GlobalSystemMediaTransportControlsSession session,
        string app,
        SessionPlayback playback,
        TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> announced)
    {
        public GlobalSystemMediaTransportControlsSession Session { get; } = session;

        public string App { get; } = app;

        public SessionPlayback Playback { get; } = playback;

        public TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> Announced { get; } = announced;

        /// <summary>Whether both events took: one that did not is subscribed anew.</summary>
        public bool Subscribed { get; set; }
    }
}

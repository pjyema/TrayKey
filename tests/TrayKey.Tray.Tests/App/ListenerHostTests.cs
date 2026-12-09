// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Core.Logging;

namespace TrayKey.Tray.Tests;

/// <summary>What the listener does with the source it listens to: media sessions are for this PC's sound only, and pausing and resuming keep the
/// source. The capture is a fake, so nothing here opens a device.</summary>
public class ListenerHostTests
{
    private static ListenerHost Host(Sources sources) => new(
        keyDetector: null, new NoTempo(), sampleRate: 22050, windowSeconds: 15, new NullDiagnosticLog(),
        makeSupervisor: buffer => new CaptureSupervisor(
            buffer, (_, source, deviceId) => sources.NewSession(source, deviceId), (_, _) => new FakeWatcher(), TimeProvider.System),
        makeMediaSessionSource: () => sources.NewMediaSessions());

    [Fact]
    public async Task OnTheMicrophone_TheMediaSessionsAreLetGo_AndFollowedAgainOnThisPc()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();
        Assert.True(host.FollowsMediaSessions);

        await host.SetSourceAsync(AudioSource.Microphone);

        Assert.Equal(AudioSource.Microphone, host.Source);
        Assert.False(host.FollowsMediaSessions);
        Assert.True(sources.MediaSessions[0].Disposed);

        await host.SetSourceAsync(AudioSource.ThisPc);

        Assert.Equal(AudioSource.ThisPc, host.Source);
        Assert.True(host.FollowsMediaSessions);
        Assert.Equal(2, sources.MediaSessions.Count);
    }

    [Fact]
    public async Task APauseAndASourceSwitchMadeWhileAStartIsUnderWay_WaitForItsEnd_AndThenTakeEffect()
    {
        var sources = new Sources { HoldFirstStart = new TaskCompletionSource() };
        await using ListenerHost host = Host(sources);

        Task start = host.StartAsync();
        await sources.NextSessionStarted(count: 1);
        Task pause = host.PauseAsync();
        Task toMicrophone = host.SetSourceAsync(AudioSource.Microphone);
        Assert.False(start.IsCompleted);
        sources.HoldFirstStart.SetResult();
        await Task.WhenAll(start, pause, toMicrophone).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // The pause found the finished start and stopped it: nothing captures, and no media session follows the microphone.
        Assert.True(sources.Sessions[0].Disposed);
        Assert.Equal(AudioSource.Microphone, host.Source);
        Assert.False(host.FollowsMediaSessions);
        Assert.All(sources.MediaSessions, session => Assert.True(session.Disposed));
    }

    [Fact]
    public async Task AskingForTheSourceAlreadyListenedTo_DoesNothing()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();

        await host.SetSourceAsync(AudioSource.ThisPc);

        Assert.Single(sources.Sessions);
        Assert.Single(sources.MediaSessions);
    }

    [Fact]
    public async Task PausingAndResumingOnTheMicrophone_KeepTheSource_AndFollowNoMediaSession()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();
        await host.SetSourceAsync(AudioSource.Microphone);

        await host.PauseAsync();
        Assert.Equal(AudioSource.Microphone, host.Source);
        await host.StartAsync();

        Assert.Equal(AudioSource.Microphone, host.Source);
        Assert.False(host.FollowsMediaSessions);
        Assert.Single(sources.MediaSessions);
        Assert.Equal(AudioSource.Microphone, sources.Sessions[^1].Source);
    }

    [Fact]
    public async Task SwitchingWhileListeningIsPaused_ChangesOnlyTheSource_AndResumingStartsIt()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();
        await host.PauseAsync();
        int sessionsBefore = sources.Sessions.Count;

        await host.SetSourceAsync(AudioSource.Microphone);

        Assert.Equal(sessionsBefore, sources.Sessions.Count);
        Assert.False(host.FollowsMediaSessions);

        await host.StartAsync();

        Assert.Equal(AudioSource.Microphone, sources.Sessions[^1].Source);
        Assert.False(host.FollowsMediaSessions);
    }

    [Fact]
    public async Task ResumingOnThisPc_FollowsTheMediaSessionsAgain()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();
        await host.SetSourceAsync(AudioSource.Microphone);
        await host.PauseAsync();
        await host.SetSourceAsync(AudioSource.ThisPc);
        Assert.False(host.FollowsMediaSessions);

        await host.StartAsync();

        Assert.True(host.FollowsMediaSessions);
    }

    [Fact]
    public async Task RetryingTheCapture_StartsANewSession()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();
        await host.SetSourceAsync(AudioSource.Microphone);

        host.RetryCapture();

        await sources.NextSessionStarted(count: 3);
        Assert.Equal(AudioSource.Microphone, sources.Sessions[2].Source);
    }

    [Fact]
    public async Task ADeviceChosenOnThisPc_MovesCapture_AndLeavesTheMediaSessionsAlone()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.StartAsync();

        await host.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");

        Assert.Equal([null, "usb-dac"], sources.DevicesAsked);
        Assert.True(host.FollowsMediaSessions);
        Assert.Single(sources.MediaSessions);
    }

    [Fact]
    public async Task ADeviceChosenBeforeListeningStarts_IsWhatTheFirstSessionCaptures()
    {
        var sources = new Sources();
        await using ListenerHost host = Host(sources);
        await host.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await host.ChooseDeviceAsync(AudioSource.Microphone, "headset");

        await host.StartAsync();
        await host.SetSourceAsync(AudioSource.Microphone);

        Assert.Equal(["usb-dac", "headset"], sources.DevicesAsked);
    }

    private static (SourceSwitch Switch, TrackHistory History, ListenerHost Host) Switching(Sources sources)
    {
        ListenerHost host = Host(sources);
        var history = new TrackHistory();
        return (new SourceSwitch(host, history, new NullDiagnosticLog()), history, host);
    }

    [Fact]
    public async Task GoingToTheMicrophone_FilesTheCurrentTrack_AndForgetsAPlayerThatPlayedUnheard()
    {
        var sources = new Sources();
        (SourceSwitch sourceSwitch, TrackHistory history, ListenerHost host) = Switching(sources);
        await using ListenerHost owner = host;
        await host.StartAsync();
        history.TrackChanged(new NowPlaying("Around the World", "Daft Punk", "Spotify"));
        int forgotten = 0;

        AudioSource now = await sourceSwitch.ToggleAsync(() => forgotten++);

        Assert.Equal(AudioSource.Microphone, now);
        Assert.Equal(AudioSource.Microphone, host.Source);
        Assert.Null(history.Current);
        Assert.Equal(1, forgotten);
    }

    [Fact]
    public async Task GoingBackToThisPc_LeavesTheHistoryAlone_AndForgetsNothing()
    {
        var sources = new Sources();
        (SourceSwitch sourceSwitch, TrackHistory history, ListenerHost host) = Switching(sources);
        await using ListenerHost owner = host;
        await host.StartAsync();
        await sourceSwitch.ToggleAsync(() => { });
        history.TrackChanged(new NowPlaying("Strobe", "deadmau5", "Spotify"));
        int forgotten = 0;

        AudioSource now = await sourceSwitch.ToggleAsync(() => forgotten++);

        Assert.Equal(AudioSource.ThisPc, now);
        Assert.NotNull(history.Current);
        Assert.Equal(0, forgotten);
    }

    [Fact]
    public void NothingAboutTheSourceIsAPersistedSetting_SoTheAppAlwaysStartsOnThisPc()
    {
        IEnumerable<string> names = typeof(TraySettings).GetProperties().Select(property => property.Name);

        Assert.DoesNotContain(names, name => name.Contains("Microphone", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Source", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The fakes of one test: every capture session and media-session source the host asked for, in order.</summary>
    private sealed class Sources
    {
        private readonly TaskCompletionSource<bool>[] started = [.. Enumerable.Range(0, 8).Select(_ => new TaskCompletionSource<bool>())];

        public List<FakeSession> Sessions { get; } = [];

        /// <summary>When set, the first session's start does not finish until this is completed.</summary>
        public TaskCompletionSource? HoldFirstStart { get; init; }

        public List<FakeMediaSessions> MediaSessions { get; } = [];

        /// <summary>The device each session was asked to capture, in order: <c>null</c> for Windows' default.</summary>
        public List<string?> DevicesAsked { get; } = [];

        public FakeSession NewSession(AudioSource source, string? deviceId)
        {
            DevicesAsked.Add(deviceId);
            int index = Sessions.Count;
            var session = new FakeSession(source, () => started[index].TrySetResult(true), index == 0 ? HoldFirstStart?.Task : null);
            Sessions.Add(session);
            return session;
        }

        public FakeMediaSessions NewMediaSessions()
        {
            var fake = new FakeMediaSessions();
            MediaSessions.Add(fake);
            return fake;
        }

        /// <summary>Completes when the <paramref name="count"/>th session has started.</summary>
        public Task<bool> NextSessionStarted(int count) =>
            started[count - 1].Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    private sealed class FakeSession(AudioSource source, Action onStarted, Task? hold = null) : ICaptureSession
    {
        public bool Disposed { get; private set; }

        public AudioSource Source => source;

        public string? DeviceName => "fake";

        public string? MixFormat => "fake";

        public string? Processing => null;

        public InputLevel? Level => null;

        public event EventHandler<Exception?>? CaptureStopped
        {
            add { }
            remove { }
        }

        public event EventHandler<CaptureProblem>? ProblemChanged
        {
            add { }
            remove { }
        }

        public Task StartAsync()
        {
            onStarted();
            return hold ?? Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeWatcher : IDeviceWatcher
    {
        public event EventHandler? DeviceChanged
        {
            add { }
            remove { }
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeMediaSessions : IMediaSessionSource
    {
        public bool Disposed { get; private set; }

        public event EventHandler<MediaSessionState?>? StateChanged
        {
            add { }
            remove { }
        }

        public Task<bool> StartAsync() => Task.FromResult(true);

        public void Dispose() => Disposed = true;
    }

    private sealed class NoTempo : ITempoDetector
    {
        public string Name => "none";

        public int RequiredSampleRate => 22050;

        public int MinimumSampleCount => 22050;

        public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out TempoScores? scores)
        {
            scores = null;
            return false;
        }
    }
}

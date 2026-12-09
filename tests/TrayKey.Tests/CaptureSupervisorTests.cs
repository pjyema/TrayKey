// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Threading.Channels;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>
/// The supervisor keeps capture alive across device changes and failures. These tests give it fake
/// sessions, a fake device watcher and a clock they control, and check what it does and in what order.
/// </summary>
public sealed class CaptureSupervisorTests : IAsyncDisposable
{
    private readonly ListeningBuffer buffer = new(1000, 15);
    private readonly ManualTimeProvider clock = new();
    private readonly List<FakeSession> sessions = [];
    private readonly List<string> order = [];
    private readonly Queue<Exception> startFailures = new();
    private OutputConnection outputOfTheNextSession = OutputConnection.Unknown;
    private int sessionsThatStopWhileStarting;
    private readonly List<AudioSource> watchedFlows = [];
    private readonly List<string?> devicesAsked = [];
    private readonly List<string?> devicesWatched = [];
    private readonly List<FakeWatcher> watchers = [];
    private readonly ListLog log = new();
    private readonly Channel<CaptureStatus> statuses = Channel.CreateUnbounded<CaptureStatus>();
    private readonly CaptureSupervisor supervisor;

    public CaptureSupervisorTests()
    {
        supervisor = new CaptureSupervisor(
            buffer,
            (_, source, deviceId) =>
            {
                devicesAsked.Add(deviceId);
                var session = new FakeSession($"{(source == AudioSource.Microphone ? "Microphone" : "Device")} {sessions.Count + 1}", order,
                    startFailures.TryDequeue(out Exception? failure) ? failure : null, source)
                { Output = outputOfTheNextSession };
                if (sessionsThatStopWhileStarting > 0)
                {
                    sessionsThatStopWhileStarting--;
                    session.WhileStarting = () => session.Stop(new InvalidOperationException("device removed"));
                }

                sessions.Add(session);
                return session;
            },
            (source, deviceId) =>
            {
                watchedFlows.Add(source);
                devicesWatched.Add(deviceId);
                var made = new FakeWatcher();
                watchers.Add(made);
                return made;
            },
            clock,
            log);
        supervisor.StatusChanged += (_, status) => statuses.Writer.TryWrite(status);
    }

    public async ValueTask DisposeAsync() => await supervisor.DisposeAsync();

    private async Task<CaptureStatus> NextStatus() =>
        await statuses.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

    /// <summary>Gives work that should not happen a moment to happen anyway, so its absence means something.</summary>
    private static Task Linger() => Task.Delay(300, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Start_CapturesTheDefaultDevice_AndSaysSo()
    {
        await supervisor.StartAsync();

        CaptureStatus status = await NextStatus();
        Assert.True(status.IsCapturing);
        Assert.Equal("Device 1", status.DeviceName);
        Assert.Equal("48 kHz stereo", status.MixFormat);
        Assert.True(sessions.Single().Started);
    }

    [Theory]
    [InlineData(OutputConnection.Bluetooth)]
    [InlineData(OutputConnection.Wired)]
    [InlineData(OutputConnection.Unknown)]
    public async Task TheOutputsConnection_PassesFromTheSessionToTheStatus(OutputConnection connection)
    {
        outputOfTheNextSession = connection;

        await supervisor.StartAsync();

        Assert.Equal(connection, (await NextStatus()).Output);
    }

    [Fact]
    public async Task Start_WatchesForDeviceChangesOnce_HoweverOftenItIsCalled()
    {
        await supervisor.StartAsync();
        await supervisor.StartAsync();

        Assert.Single(watchedFlows);
    }

    [Fact]
    public async Task ADeviceChange_MovesCaptureToTheNewDevice_AfterAShortSettle()
    {
        await supervisor.StartAsync();
        await NextStatus();
        long segment = buffer.Segment;

        watchers[^1].Raise();
        await clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromMilliseconds(300), Assert.Single(clock.Delays));
        Assert.Single(sessions);   // nothing moves until the settle time has passed

        clock.FireAll();
        CaptureStatus status = await NextStatus();

        Assert.Equal("Device 2", status.DeviceName);
        Assert.True(sessions[0].Disposed);
        Assert.True(sessions[1].Started);
        Assert.Equal(segment + 1, buffer.Segment);   // audio from two devices is not one piece of music
    }

    [Fact]
    public async Task ABurstOfDeviceChanges_IsOneRestart()
    {
        await supervisor.StartAsync();
        await NextStatus();

        for (int i = 0; i < 5; i++)
        {
            watchers[^1].Raise();
        }

        await clock.NextTimerAsync();
        Assert.Single(clock.Delays);
        clock.FireAll();
        await NextStatus();
        await Linger();

        Assert.Equal(2, sessions.Count);
    }

    [Fact]
    public async Task TheOldSessionIsGone_BeforeTheNewOneStarts()
    {
        await supervisor.StartAsync();
        await NextStatus();

        watchers[^1].Raise();
        await clock.NextTimerAsync();
        clock.FireAll();
        await NextStatus();

        Assert.Equal(["Device 1 start", "Device 1 dispose", "Device 2 start"], order);
    }

    [Fact]
    public async Task TheOldSessionEndingItself_WhileItIsReplaced_DoesNotCauseAnotherRestart()
    {
        await supervisor.StartAsync();
        await NextStatus();
        sessions[0].StopsWhenDisposed = true;   // as a real recorder does when it is stopped

        watchers[^1].Raise();
        await clock.NextTimerAsync();
        clock.FireAll();
        await NextStatus();
        await Linger();

        Assert.Equal(2, sessions.Count);
        Assert.Single(clock.Delays);   // no restart was scheduled for the stop we caused ourselves
    }

    [Fact]
    public async Task AFailedStart_ReportsWhy_AndRetriesEveryFewSeconds_UntilItWorks()
    {
        startFailures.Enqueue(new InvalidOperationException("no device"));
        startFailures.Enqueue(new InvalidOperationException("still no device"));

        await supervisor.StartAsync();
        CaptureStatus first = await NextStatus();

        Assert.False(first.IsCapturing);
        Assert.Equal(CaptureProblem.NoUsableDevice, first.Problem);   // no exception text on the screen
        Assert.Contains(log.Messages, m => m.Contains("no device"));  // it is in the log
        Assert.True(sessions[0].Disposed);
        await clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(3), Assert.Single(clock.Delays));

        clock.FireAll();
        CaptureStatus second = await NextStatus();
        Assert.Equal(CaptureProblem.NoUsableDevice, second.Problem);
        Assert.Contains(log.Messages, m => m.Contains("still no device"));
        await clock.NextTimerAsync();
        Assert.Equal(2, clock.Delays.Count);

        clock.FireAll();
        CaptureStatus third = await NextStatus();
        Assert.True(third.IsCapturing);
        Assert.Equal("Device 3", third.DeviceName);
    }

    [Fact]
    public async Task ASessionThatStopsOnItsOwn_IsReplaced_AfterASecond()
    {
        await supervisor.StartAsync();
        await NextStatus();

        sessions[0].Stop(new InvalidOperationException("device removed"));
        CaptureStatus stopped = await NextStatus();

        Assert.False(stopped.IsCapturing);
        Assert.Equal(CaptureProblem.DeviceStopped, stopped.Problem);
        Assert.Contains(log.Messages, m => m.Contains("device removed"));
        await clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(1), Assert.Single(clock.Delays));

        clock.FireAll();
        CaptureStatus recovered = await NextStatus();

        Assert.True(recovered.IsCapturing);
        Assert.Equal("Device 2", recovered.DeviceName);
    }

    [Fact]
    public async Task ASessionThatStopsWhileItIsStarting_IsReplaced_AfterASecond()
    {
        sessionsThatStopWhileStarting = 1;

        await supervisor.StartAsync();
        CaptureStatus stopped = await NextStatus();

        Assert.Equal(CaptureProblem.DeviceStopped, stopped.Problem);   // its event reached the supervisor, though the start had not returned
        await NextStatus();                                              // the start returned
        await clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(1), Assert.Single(clock.Delays));

        clock.FireAll();
        CaptureStatus recovered = await NextStatus();

        Assert.True(recovered.IsCapturing);
        Assert.Equal("Device 2", recovered.DeviceName);
        Assert.True(sessions[0].Disposed);
    }

    [Fact]
    public async Task AFailedStart_LeavesNoHookOnTheSession()
    {
        startFailures.Enqueue(new InvalidOperationException("no device"));
        await supervisor.StartAsync();
        await NextStatus();

        sessions[0].Stop(new InvalidOperationException("late"));
        sessions[0].Raise(CaptureProblem.MicrophoneSilent);
        await Linger();

        Assert.False(statuses.Reader.TryRead(out _));
        Assert.Single(clock.Delays);      // the retry after the failed start, and no restart for a session that was let go
    }

    [Fact]
    public async Task StartingCapture_DoesNotRunOnTheCallersThread()
    {
        await OnADedicatedThread(supervisor.StartAsync);

        Assert.True(sessions.Single().StartedOnAPoolThread);
    }

    [Fact]
    public async Task SwitchingTheSource_DoesNotRunOnTheCallersThread()
    {
        await supervisor.StartAsync();
        await NextStatus();

        await OnADedicatedThread(() => supervisor.SwitchSourceAsync(AudioSource.Microphone));

        Assert.True(sessions[^1].StartedOnAPoolThread);
        Assert.Equal(AudioSource.Microphone, sessions[^1].Source);
    }

    /// <summary>Calls from a thread that is not the pool's, as the tray's UI thread is: what the call does before its first real wait would run on
    /// it, and whether the work moved to the pool is then what the session sees.</summary>
    private static async Task OnADedicatedThread(Func<Task> call)
    {
        Task? started = null;
        var thread = new Thread(() => started = call());
        thread.Start();
        thread.Join();
        await started!;
    }

    [Fact]
    public async Task ResumingFromSleep_RebuildsCaptureAtOnce()
    {
        await supervisor.StartAsync();
        await NextStatus();

        supervisor.RequestRestart();
        CaptureStatus status = await NextStatus();

        Assert.Equal("Device 2", status.DeviceName);
        Assert.Empty(clock.Delays);   // no waiting: a session that survived sleep in name delivers nothing
    }

    [Fact]
    public async Task Stopping_ReleasesTheDevice_AndReportsIt()
    {
        await supervisor.StartAsync();
        await NextStatus();

        await supervisor.StopAsync();
        CaptureStatus status = await NextStatus();

        Assert.False(status.IsCapturing);
        Assert.Null(status.DeviceName);
        Assert.Equal(CaptureProblem.None, status.Problem);
        Assert.True(sessions[0].Disposed);
    }

    [Fact]
    public async Task StoppingDuringAPendingRestart_LeavesCaptureStopped()
    {
        await supervisor.StartAsync();
        await NextStatus();
        watchers[^1].Raise();
        await clock.NextTimerAsync();

        await supervisor.StopAsync();
        await NextStatus();
        clock.FireAll();
        await Linger();

        Assert.Single(sessions);   // the pending restart did not bring capture back
        Assert.False(supervisor.Status.IsCapturing);
        Assert.False(statuses.Reader.TryRead(out _));
    }

    [Fact]
    public async Task DisposingDuringAPendingRestart_CancelsIt_AndReleasesEverything()
    {
        await supervisor.StartAsync();
        await NextStatus();
        watchers[^1].Raise();
        await clock.NextTimerAsync();

        await supervisor.DisposeAsync();
        clock.FireAll();
        await Linger();

        Assert.Single(sessions);
        Assert.True(sessions[0].Disposed);
        Assert.True(watchers.Single().Disposed);
    }

    [Fact]
    public async Task EachRestart_IsRecorded_WithItsReason()
    {
        await supervisor.StartAsync();
        await NextStatus();

        watchers[^1].Raise();
        await clock.NextTimerAsync();
        clock.FireAll();
        await NextStatus();
        supervisor.RequestRestart();
        await NextStatus();

        Assert.Contains(log.Messages, m => m == "started on Device 1 (48 kHz stereo)");
        Assert.Contains(log.Messages, m => m == "restart in 300 ms: the output device changed");
        Assert.Contains(log.Messages, m => m == "started on Device 2 (48 kHz stereo)");
        Assert.Contains(log.Messages, m => m == "restart in 0 ms: asked to rebuild (for example after sleep)");
        Assert.Contains(log.Messages, m => m == "started on Device 3 (48 kHz stereo)");
    }

    [Fact]
    public async Task ARestart_MarksTheNewSegmentAsADeviceChange()
    {
        await supervisor.StartAsync();
        await NextStatus();

        Assert.Equal(SegmentCause.DeviceChange, buffer.LastSegmentCause);
    }

    [Fact]
    public async Task SwitchingToTheMicrophone_BuildsANewSession_AndAWatcherOfTheInputDevices_AndANewSegment()
    {
        await supervisor.StartAsync();
        await NextStatus();
        long segment = buffer.Segment;

        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        CaptureStatus status = await NextStatus();

        Assert.Equal(AudioSource.Microphone, supervisor.Source);
        Assert.True(status.IsCapturing);
        Assert.Equal(AudioSource.Microphone, status.Source);
        Assert.Equal("Microphone 2", status.DeviceName);
        Assert.Equal("raw", status.Processing);
        Assert.Equal([AudioSource.ThisPc, AudioSource.Microphone], watchedFlows);
        Assert.True(watchers[0].Disposed);
        Assert.False(watchers[1].Disposed);
        Assert.Equal(["Device 1 start", "Device 1 dispose", "Microphone 2 start"], order);
        Assert.Equal(segment + 1, buffer.Segment);
        Assert.Equal(SegmentCause.DeviceChange, buffer.LastSegmentCause);
    }

    [Fact]
    public async Task SwitchingBack_GivesTodaysSession_OnThePcsSound_WithNoProcessing()
    {
        await supervisor.StartAsync();
        await NextStatus();
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await NextStatus();

        await supervisor.SwitchSourceAsync(AudioSource.ThisPc);
        CaptureStatus status = await NextStatus();

        Assert.Equal(AudioSource.ThisPc, status.Source);
        Assert.Null(status.Processing);
        Assert.Equal(AudioSource.ThisPc, sessions[^1].Source);
        Assert.Equal([AudioSource.ThisPc, AudioSource.Microphone, AudioSource.ThisPc], watchedFlows);
    }

    [Fact]
    public async Task SwitchingToTheSourceItAlreadyHas_DoesNothing()
    {
        await supervisor.StartAsync();
        await NextStatus();

        await supervisor.SwitchSourceAsync(AudioSource.ThisPc);
        await Linger();

        Assert.Single(sessions);
        Assert.False(statuses.Reader.TryRead(out _));
    }

    [Fact]
    public async Task SwitchingWhileStopped_ChangesWhatTheNextStartListensTo_AndLeavesNoWatcherOfTheOldKind()
    {
        await supervisor.StartAsync();
        await NextStatus();
        await supervisor.StopAsync();
        await NextStatus();

        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        Assert.Single(sessions);
        await supervisor.StartAsync();
        CaptureStatus status = await NextStatus();

        Assert.Equal(AudioSource.Microphone, status.Source);
        Assert.Equal([AudioSource.ThisPc, AudioSource.Microphone], watchedFlows);
        Assert.True(watchers[0].Disposed);
    }

    [Fact]
    public async Task ByDefault_NoDeviceIsAsked_OfTheSessionOrTheWatcher()
    {
        await supervisor.StartAsync();
        await NextStatus();

        Assert.Equal([(string?)null], devicesAsked);
        Assert.Equal([(string?)null], devicesWatched);
    }

    [Fact]
    public async Task ChoosingTheDeviceOfTheSourceListenedTo_MovesCaptureToIt_WithAWatcherForIt_AndANewSegment()
    {
        await supervisor.StartAsync();
        await NextStatus();
        long segment = buffer.Segment;

        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        CaptureStatus status = await NextStatus();

        Assert.True(status.IsCapturing);
        Assert.Equal("Device 2", status.DeviceName);
        Assert.Equal([null, "usb-dac"], devicesAsked);
        Assert.Equal([null, "usb-dac"], devicesWatched);
        Assert.True(watchers[0].Disposed);
        Assert.False(watchers[1].Disposed);
        Assert.Equal(["Device 1 start", "Device 1 dispose", "Device 2 start"], order);
        Assert.Equal(segment + 1, buffer.Segment);
    }

    [Fact]
    public async Task ChoosingTheDeviceAlreadyChosen_DoesNothing()
    {
        await supervisor.StartAsync();
        await NextStatus();
        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await NextStatus();

        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await Linger();

        Assert.Equal(2, sessions.Count);
        Assert.False(statuses.Reader.TryRead(out _));
    }

    [Fact]
    public async Task ChoosingWindowsDefaultAgain_MovesCaptureBack()
    {
        await supervisor.StartAsync();
        await NextStatus();
        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await NextStatus();

        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, null);
        await NextStatus();

        Assert.Equal([null, "usb-dac", null], devicesAsked);
        Assert.Equal([null, "usb-dac", null], devicesWatched);
    }

    [Fact]
    public async Task ChoosingTheDeviceOfTheOtherSource_StartsNothing_ButIsUsedWhenThatSourceIsListenedTo()
    {
        await supervisor.StartAsync();
        await NextStatus();

        await supervisor.ChooseDeviceAsync(AudioSource.Microphone, "headset");
        await Linger();
        Assert.Single(sessions);
        Assert.Single(watchers);

        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        CaptureStatus status = await NextStatus();

        Assert.Equal(AudioSource.Microphone, status.Source);
        Assert.Equal([null, "headset"], devicesAsked);
        Assert.Equal([null, "headset"], devicesWatched);
    }

    [Fact]
    public async Task EachSourceKeepsItsOwnDevice_AcrossSwitches()
    {
        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await supervisor.ChooseDeviceAsync(AudioSource.Microphone, "headset");
        await supervisor.StartAsync();
        await NextStatus();
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await NextStatus();
        await supervisor.SwitchSourceAsync(AudioSource.ThisPc);
        await NextStatus();

        Assert.Equal(["usb-dac", "headset", "usb-dac"], devicesAsked);
        Assert.Equal(["usb-dac", "headset", "usb-dac"], devicesWatched);
    }

    [Fact]
    public async Task ChoosingADeviceWhileStopped_StartsNothing_AndTheNextStartUsesIt()
    {
        await supervisor.StartAsync();
        await NextStatus();
        await supervisor.StopAsync();
        await NextStatus();

        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await Linger();
        Assert.Single(sessions);

        await supervisor.StartAsync();
        await NextStatus();

        Assert.Equal([null, "usb-dac"], devicesAsked);
        Assert.Equal([null, "usb-dac"], devicesWatched);
        Assert.True(watchers[0].Disposed);
    }

    [Fact]
    public async Task ARestart_KeepsTheChosenDevice()
    {
        await supervisor.ChooseDeviceAsync(AudioSource.ThisPc, "usb-dac");
        await supervisor.StartAsync();
        await NextStatus();

        supervisor.RequestRestart();
        await NextStatus();

        Assert.Equal(["usb-dac", "usb-dac"], devicesAsked);
    }

    [Fact]
    public async Task ABlockedMicrophone_IsReported_AndNeverRetried_ButRequestRestartTriesAgain()
    {
        startFailures.Enqueue(new UnauthorizedAccessException());
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await supervisor.StartAsync();

        CaptureStatus blocked = await NextStatus();
        Assert.Equal(CaptureProblem.MicrophoneBlocked, blocked.Problem);
        Assert.False(blocked.IsCapturing);
        Assert.Equal(AudioSource.Microphone, blocked.Source);

        clock.FireAll();                  // whatever was waiting, however long: nothing is
        await Linger();
        Assert.Empty(clock.Delays);       // no retry was scheduled against a refusal
        Assert.Single(sessions);

        supervisor.RequestRestart();
        CaptureStatus again = await NextStatus();
        Assert.True(again.IsCapturing);
        Assert.Equal(2, sessions.Count);
    }

    [Fact]
    public async Task ANoMicrophoneFailure_IsReported_AndRetriedEveryThreeSeconds()
    {
        startFailures.Enqueue(new HResultException("no device is available", unchecked((int)0x80070490)));
        startFailures.Enqueue(new HResultException("no device is available", unchecked((int)0x80070490)));
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await supervisor.StartAsync();

        CaptureStatus first = await NextStatus();
        Assert.Equal(CaptureProblem.NoMicrophone, first.Problem);
        await clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(3), Assert.Single(clock.Delays));

        clock.FireAll();
        CaptureStatus second = await NextStatus();
        Assert.Equal(CaptureProblem.NoMicrophone, second.Problem);
        await clock.NextTimerAsync();
        Assert.Equal(2, clock.Delays.Count);

        clock.FireAll();
        Assert.True((await NextStatus()).IsCapturing);
    }

    [Fact]
    public async Task AMicrophoneThatCannotBeOpenedForAnotherReason_IsUnavailable_AndRetried()
    {
        startFailures.Enqueue(new InvalidOperationException("in use"));
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await supervisor.StartAsync();

        CaptureStatus status = await NextStatus();

        Assert.Equal(CaptureProblem.MicrophoneUnavailable, status.Problem);
        await clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(3), Assert.Single(clock.Delays));
    }

    [Fact]
    public async Task AMicrophoneThatDeliversOnlyZeros_IsASilentStatus_AndSoundClearsIt()
    {
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await supervisor.StartAsync();
        await NextStatus();

        sessions[0].Raise(CaptureProblem.MicrophoneSilent);
        CaptureStatus silent = await NextStatus();
        sessions[0].Raise(CaptureProblem.None);
        CaptureStatus sound = await NextStatus();

        Assert.True(silent.IsCapturing);
        Assert.Equal(CaptureProblem.MicrophoneSilent, silent.Problem);
        Assert.Equal("Microphone 1", silent.DeviceName);
        Assert.Equal("raw", silent.Processing);
        Assert.Equal(CaptureProblem.None, sound.Problem);
    }

    [Fact]
    public async Task AProblemFromASessionThatWasReplaced_IsIgnored()
    {
        await supervisor.SwitchSourceAsync(AudioSource.Microphone);
        await supervisor.StartAsync();
        await NextStatus();
        supervisor.RequestRestart();
        await NextStatus();

        sessions[0].Raise(CaptureProblem.MicrophoneSilent);
        await Linger();

        Assert.False(statuses.Reader.TryRead(out _));
        Assert.Equal(CaptureProblem.None, supervisor.Status.Problem);
    }

    private sealed class FakeSession(string name, List<string> order, Exception? failure, AudioSource source = AudioSource.ThisPc) : ICaptureSession
    {
        public bool Started { get; private set; }

        /// <summary>Whether <see cref="StartAsync"/> ran on a thread of the pool.</summary>
        public bool StartedOnAPoolThread { get; private set; }

        /// <summary>Done at the end of <see cref="StartAsync"/>, before it returns: a device lost as the start finishes.</summary>
        public Action? WhileStarting { get; set; }

        public AudioSource Source => source;

        public string? Processing => source == AudioSource.Microphone ? "raw" : null;

        public InputLevel? Level => null;

        /// <summary>How the fake's output is connected, which a real session finds as it starts.</summary>
        public OutputConnection Output { get; init; } = OutputConnection.Unknown;

        public event EventHandler<CaptureProblem>? ProblemChanged;

        public void Raise(CaptureProblem problem) => ProblemChanged?.Invoke(this, problem);

        public bool Disposed { get; private set; }

        /// <summary>Whether disposing raises <see cref="CaptureStopped"/>, as stopping a real recorder does.</summary>
        public bool StopsWhenDisposed { get; set; }

        public string? DeviceName => name;

        public string? MixFormat => "48 kHz stereo";

        public event EventHandler<Exception?>? CaptureStopped;

        public Task StartAsync()
        {
            order.Add($"{name} start");
            if (failure is not null)
            {
                throw failure;
            }

            Started = true;
            StartedOnAPoolThread = Thread.CurrentThread.IsThreadPoolThread;
            WhileStarting?.Invoke();
            return Task.CompletedTask;
        }

        public void Stop(Exception? exception) => CaptureStopped?.Invoke(this, exception);

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            order.Add($"{name} dispose");
            if (StopsWhenDisposed)
            {
                Stop(null);
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeWatcher : IDeviceWatcher
    {
        public bool Disposed { get; private set; }

        public event EventHandler? DeviceChanged;

        public void Raise() => DeviceChanged?.Invoke(this, EventArgs.Empty);

        public void Dispose() => Disposed = true;
    }

    private sealed class ListLog : IDiagnosticLog
    {
        private readonly List<DiagnosticEvent> events = [];

        public IEnumerable<string> Messages
        {
            get
            {
                lock (events)
                {
                    return [.. events.Select(e => e.Message)];
                }
            }
        }

        public void Record(string category, string message)
        {
            lock (events)
            {
                events.Add(new DiagnosticEvent(DateTimeOffset.UnixEpoch, category, message));
            }
        }

        public IReadOnlyList<DiagnosticEvent> Recent(int count)
        {
            lock (events)
            {
                return [.. events.TakeLast(count)];
            }
        }
    }
}

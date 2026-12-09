// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using TrayKey.Core.Analysis;

namespace TrayKey.Audio;

/// <summary>Keeps loopback capture running on whatever the default output device currently is, or on the device the person chose, across device
/// switches, unplugging and capture failures.</summary>
/// <remarks>
/// A <see cref="WasapiCaptureSession"/> is bound to one device for life and NAudio's own stream routing cannot be used with loopback, so
/// this class does the routing by hand: when the default device changes or the session dies (device removed, driver reset, often on
/// resume from sleep) it throws the session away and builds a new one on the new default, retrying every few seconds while there is no
/// usable device. Every restart starts a new <see cref="ListeningBuffer"/> segment, since audio from two devices is not one piece of
/// music. Device notifications arrive on a Windows audio thread that must not call back into the audio stack, so all rebuilding happens on
/// the thread pool, one restart at a time. The source is this PC's sound or the microphone (<see cref="SwitchSourceAsync"/>); switching
/// builds a new session and a new watcher for the other kind of device. A microphone that Windows refuses is not retried
/// (<see cref="RequestRestart"/> tries again), since a refusal would be repeated every few seconds for ever. Each source has the device the person
/// chose for it, or Windows' default (<see cref="ChooseDeviceAsync"/>); a chosen device that is not plugged in is replaced by the default until it
/// is back, and capture moves to it again then.
/// </remarks>
[SupportedOSPlatform("windows6.1")]
public sealed class CaptureSupervisor : IAsyncDisposable
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private readonly ListeningBuffer buffer;
    private readonly Func<ListeningBuffer, AudioSource, string?, ICaptureSession> createSession;
    private readonly Func<AudioSource, string?, IDeviceWatcher> createDeviceWatcher;
    private readonly TimeProvider timeProvider;
    private readonly IDiagnosticLog log;
    private readonly SemaphoreSlim restartGate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();

    private IDeviceWatcher? deviceWatcher;
    private ICaptureSession? capture;
    private volatile bool wanted;
    private int pendingRestart;
    private int disposed;
    private string? outputDeviceId;
    private string? inputDeviceId;

    public CaptureSupervisor(
        ListeningBuffer buffer, IDiagnosticLog? log = null, MicrophoneProcessing processing = MicrophoneProcessing.Raw,
        MicrophoneLevelOptions? stage = null)
        : this(
            buffer, (b, source, deviceId) => new WasapiCaptureSession(b, source, log, processing, stage, deviceId),
            (source, deviceId) => new SystemDeviceWatcher(source, deviceId), TimeProvider.System, log)
    {
    }

    /// <summary>Supervises capture built from the given parts, so that the restart logic can be tested with fakes
    /// and a clock the test controls. Both are given the device chosen for the source, or <c>null</c> for Windows' default.</summary>
    public CaptureSupervisor(
        ListeningBuffer buffer,
        Func<ListeningBuffer, AudioSource, string?, ICaptureSession> createSession,
        Func<AudioSource, string?, IDeviceWatcher> createDeviceWatcher,
        TimeProvider timeProvider,
        IDiagnosticLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(createSession);
        ArgumentNullException.ThrowIfNull(createDeviceWatcher);
        ArgumentNullException.ThrowIfNull(timeProvider);
        this.buffer = buffer;
        this.createSession = createSession;
        this.createDeviceWatcher = createDeviceWatcher;
        this.timeProvider = timeProvider;
        this.log = log ?? NullDiagnosticLog.Instance;
        Status = new CaptureStatus(false, null, CaptureProblem.None);
    }

    public CaptureStatus Status { get; private set; }

    /// <summary>What is listened to: this PC's sound until <see cref="SwitchSourceAsync"/> says the microphone.</summary>
    public AudioSource Source { get; private set; }

    /// <summary>The level of the last second the microphone delivered, or <c>null</c> when it is not the microphone that is captured.</summary>
    public InputLevel? Level => capture?.Level;

    /// <summary>The stage the microphone's audio goes through while the microphone is listened to, or <c>null</c>.</summary>
    public MicrophoneLevel? Stage => capture?.Stage;

    /// <summary>Raised on a thread-pool thread whenever <see cref="Status"/> changes.</summary>
    public event EventHandler<CaptureStatus>? StatusChanged;

    /// <summary>Starts capturing. The work runs on the thread pool, not on the caller's thread: a host calls this from its UI thread, and
    /// opening a device and asking Windows how it is connected can take a good part of a second.</summary>
    public Task StartAsync() => Task.Run(StartCoreAsync);

    private async Task StartCoreAsync()
    {
        wanted = true;

        // The watcher is made and released only under the gate, as the source switch and the device choice do.
        await restartGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            if (deviceWatcher is null)
            {
                WatchDevices();
            }
        }
        finally
        {
            restartGate.Release();
        }

        await RestartAsync().ConfigureAwait(false);
    }

    /// <summary>Listens to the device the person chose for <paramref name="source"/> (<see cref="AudioDevice.Id"/>), or to Windows' default one
    /// when <paramref name="deviceId"/> is <c>null</c>. The choice is kept for every later start of that source; if it is the source listened to,
    /// capture moves to the device at once, with a new buffer segment. Like <see cref="SwitchSourceAsync"/> it runs on the thread pool under the
    /// restart gate, and it does nothing if the device is the one already chosen.</summary>
    public Task ChooseDeviceAsync(AudioSource source, string? deviceId) => Task.Run(() => ChooseDeviceCoreAsync(source, deviceId));

    private async Task ChooseDeviceCoreAsync(AudioSource source, string? deviceId)
    {
        await restartGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            if (deviceId == DeviceOf(source))
            {
                return;
            }

            if (source == AudioSource.Microphone)
            {
                inputDeviceId = deviceId;
            }
            else
            {
                outputDeviceId = deviceId;
            }

            string what = source == AudioSource.Microphone ? "the microphone" : "the output";
            log.Record("capture", $"{what} {(deviceId is null ? "follows Windows' default" : "is a device chosen in the app")}");
            if (source != Source)
            {
                return;
            }

            ReleaseWatcher();       // a watcher of the device chosen before would tell of the wrong changes (StartAsync makes the next one)
            if (!wanted)
            {
                return;
            }

            WatchDevices();
            await StartSessionAsync().ConfigureAwait(false);
        }
        finally
        {
            restartGate.Release();
        }
    }

    private string? DeviceOf(AudioSource source) => source == AudioSource.Microphone ? inputDeviceId : outputDeviceId;

    /// <summary>Starts watching for what moves the device of the source listened to, in place of any earlier watcher.</summary>
    private void WatchDevices()
    {
        deviceWatcher = createDeviceWatcher(Source, DeviceOf(Source));
        deviceWatcher.DeviceChanged += OnDeviceChanged;
    }

    /// <summary>Listens to something else: the current session and watcher are let go, a new buffer segment starts (the audio of another source
    /// is not one piece of music), and a session and watcher for <paramref name="source"/> start. Done under the restart gate, so it cannot
    /// cross a restart in progress, and on the thread pool, as <see cref="StartAsync"/> is. Nothing happens if the source is the one already
    /// listened to.</summary>
    public Task SwitchSourceAsync(AudioSource source) => Task.Run(() => SwitchSourceCoreAsync(source));

    private async Task SwitchSourceCoreAsync(AudioSource source)
    {
        await restartGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            if (source == Source)
            {
                return;
            }

            Source = source;
            log.Record("capture", $"listening to {(source == AudioSource.Microphone ? "the microphone" : "this PC's sound")}");
            ReleaseWatcher();       // a watcher of the other kind of device would tell of the wrong changes (StartAsync makes the next one)
            if (!wanted)
            {
                return;
            }

            WatchDevices();
            await StartSessionAsync().ConfigureAwait(false);
        }
        finally
        {
            restartGate.Release();
        }
    }

    /// <summary>Stops capturing. Nothing is captured - or costs anything - until started again.</summary>
    public async Task StopAsync()
    {
        wanted = false;
        await restartGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await DisposeCaptureAsync().ConfigureAwait(false);
            log.Record("capture", "stopped on request");
            SetStatus(new CaptureStatus(false, null, CaptureProblem.None, Source: Source));
        }
        finally
        {
            restartGate.Release();
        }
    }

    /// <summary>Rebuilds the capture session now, e.g. after the system resumes from sleep, when a session
    /// can survive in name but deliver nothing.</summary>
    public void RequestRestart() => ScheduleRestart(TimeSpan.Zero, "asked to rebuild (for example after sleep)");

    private void OnDeviceChanged(object? sender, EventArgs e) =>
        ScheduleRestart(
            TimeSpan.FromMilliseconds(300),
            Source == AudioSource.Microphone ? "the input device changed" : "the output device changed");

    private void OnProblemChanged(object? sender, CaptureProblem problem)
    {
        if (wanted && capture is { } running)
        {
            SetStatus(new CaptureStatus(true, running.DeviceName, problem, running.MixFormat, Source, running.Processing, running.Output));
        }
    }

    private void OnCaptureStopped(object? sender, Exception? exception)
    {
        if (wanted)
        {
            // The detail is for the log; what the person sees never carries an exception's own words.
            log.Record("capture", "session stopped", exception);
            SetStatus(new CaptureStatus(false, null, CaptureProblem.DeviceStopped, Source: Source));
            ScheduleRestart(TimeSpan.FromSeconds(1), "the session stopped");
        }
    }

    private void ScheduleRestart(TimeSpan delay, string reason)
    {
        // Collapse bursts - unplugging a headset raises several notifications - into one restart.
        if (Interlocked.Exchange(ref pendingRestart, 1) == 1)
        {
            return;
        }

        log.Record(
            "capture", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"restart in {delay.TotalMilliseconds:F0} ms: {reason}"));

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, timeProvider, lifetime.Token).ConfigureAwait(false);
                Interlocked.Exchange(ref pendingRestart, 0);
                await RestartAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                // Disposed while waiting, or just after: nothing is left to restart.
            }
        });
    }

    private async Task RestartAsync()
    {
        await restartGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            if (!wanted)
            {
                return;
            }

            await StartSessionAsync().ConfigureAwait(false);
        }
        finally
        {
            restartGate.Release();
        }
    }

    /// <summary>Lets the session go and starts a new one on the source, under the restart gate. A failure is the status and, unless it is a
    /// refusal, a retry in a few seconds.</summary>
    private async Task StartSessionAsync()
    {
        await DisposeCaptureAsync().ConfigureAwait(false);
        buffer.StartNewSegment(SegmentCause.DeviceChange);

        ICaptureSession next = createSession(buffer, Source, DeviceOf(Source));

        // Hooked before it starts: a device lost in the moments after the start (a headset switching off as it connects) would otherwise raise
        // its event to nobody, and capture would stay dead with nothing to restart it.
        next.CaptureStopped += OnCaptureStopped;
        next.ProblemChanged += OnProblemChanged;
        try
        {
            await next.StartAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            next.CaptureStopped -= OnCaptureStopped;
            next.ProblemChanged -= OnProblemChanged;
            await next.DisposeAsync().ConfigureAwait(false);
            log.Record("capture", "start failed", exception);
            CaptureProblem problem = CaptureErrors.Classify(exception, Source);
            SetStatus(new CaptureStatus(false, null, problem, Source: Source));
            if (problem != CaptureProblem.MicrophoneBlocked)
            {
                ScheduleRestart(RetryDelay, "the last start failed");
            }

            return;
        }

        capture = next;
        log.Record("capture", $"started on {next.DeviceName} ({next.MixFormat})");
        SetStatus(new CaptureStatus(true, next.DeviceName, CaptureProblem.None, next.MixFormat, Source, next.Processing, next.Output));
    }

    private async Task DisposeCaptureAsync()
    {
        ICaptureSession? old = capture;
        capture = null;
        if (old is not null)
        {
            old.CaptureStopped -= OnCaptureStopped;
            old.ProblemChanged -= OnProblemChanged;
            await old.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void ReleaseWatcher()
    {
        if (deviceWatcher is not null)
        {
            deviceWatcher.DeviceChanged -= OnDeviceChanged;
            deviceWatcher.Dispose();
            deviceWatcher = null;
        }
    }

    private void SetStatus(CaptureStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    public async ValueTask DisposeAsync()
    {
        // Safe to call twice: a host that disposes on two paths (a using and an explicit shutdown)
        // must not crash on the second.
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        wanted = false;
        await lifetime.CancelAsync().ConfigureAwait(false);

        await restartGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ReleaseWatcher();
            await DisposeCaptureAsync().ConfigureAwait(false);
        }
        finally
        {
            restartGate.Release();
        }

        lifetime.Dispose();
        restartGate.Dispose();
    }
}

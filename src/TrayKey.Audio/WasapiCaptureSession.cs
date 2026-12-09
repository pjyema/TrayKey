// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TrayKey.Core.Analysis;

namespace TrayKey.Audio;

/// <summary>Captures whatever the default output device (or the one chosen instead) is playing, or the sound in the room from the default
/// microphone (or the one chosen instead), and feeds it, as mono audio at the analysis sample rate, into a <see cref="ListeningBuffer"/>.</summary>
/// <remarks>
/// It uses NAudio 3's <see cref="WasapiRecorderBuilder"/>, not the legacy <c>WasapiLoopbackCapture</c>.
/// <c>WithDefaultDeviceStreamRouting()</c> does not work for loopback: it follows the
/// default <i>capture</i> device and the builder rejects combining it with loopback, so following the default <i>render</i> device across
/// a change is done by hand in
/// <see cref="CaptureSupervisor"/>; on its own this class ends the session on any device change and reports it through
/// <see cref="CaptureStopped"/>. Loopback delivers no callbacks while the device renders silence, so "nothing is playing" and "capture has
/// died" look identical from here: every block is stamped with its arrival time (<see cref="Environment.TickCount64"/>, steps of 15.6 ms:
/// enough to see a gap) and with the packet's own QPC position (WASAPI's, in units of 100 ns on the
/// <see cref="System.Diagnostics.Stopwatch"/> clock), which <see cref="ListeningBuffer.TimeOf"/> turns into a time for every sample. The
/// buffer decides what a gap means; the gap and silence rules read the arrival time and nothing else. The microphone is the default
/// <i>capture</i> device in the console role (what Windows calls the input, and what NAudio itself uses), in shared mode with event sync,
/// asked for raw (unprocessed) audio when the device offers it, never in communications mode. Its packets carry the time they were
/// <i>captured</i>, where loopback's carry the time they will be heard. It delivers a stream even in a silent room, so exact zeros for
/// <see cref="SilenceWatch.DefaultAfter"/> mean it is muted or blocked (<see cref="ProblemChanged"/>).
/// </remarks>
[SupportedOSPlatform("windows6.1")]
public sealed class WasapiCaptureSession : ICaptureSession
{
    /// <summary><c>System.Devices.AudioDevice.RawProcessingSupported</c>: whether the endpoint can be captured without Windows' processing. NAudio's
    /// <see cref="PropertyKeys"/> lacks it.</summary>
    private static readonly PropertyKey RawProcessingSupported = new(new Guid("8943b373-388c-4395-b557-bc6dbaffafdb"), 2);

    private readonly ListeningBuffer buffer;
    private readonly AudioSource source;
    private readonly MicrophoneProcessing processingAsked;
    private readonly MicrophoneLevel? stage;
    private readonly string? chosenDeviceId;
    private readonly IDiagnosticLog log;
    private readonly Lock gate = new();

    private WasapiRecorder? recorder;
    private MMDevice? endpoint;
    private MonoResampler? resampler;
    private SilenceWatch? silence;

    /// <summary>A capture of <paramref name="source"/> from the device <paramref name="deviceId"/> (<see cref="AudioDevice.Id"/>), or from Windows'
    /// default device of its kind when it is <c>null</c> or the device is not plugged in.</summary>
    public WasapiCaptureSession(
        ListeningBuffer buffer, AudioSource source = AudioSource.ThisPc, IDiagnosticLog? log = null,
        MicrophoneProcessing processing = MicrophoneProcessing.Raw, MicrophoneLevelOptions? stage = null, string? deviceId = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        this.buffer = buffer;
        this.source = source;
        chosenDeviceId = deviceId;
        processingAsked = processing;
        this.log = log ?? NullDiagnosticLog.Instance;
        if (source == AudioSource.Microphone)
        {
            Level = new InputLevel(buffer.SampleRate);
            this.stage = new MicrophoneLevel(buffer.SampleRate, stage);
        }
    }

    public string? DeviceName { get; private set; }

    public WaveFormat? SourceFormat { get; private set; }

    /// <inheritdoc/>
    public string? MixFormat => SourceFormat?.ToString();

    /// <inheritdoc/>
    public string? Processing { get; private set; }

    /// <summary>The level of the last second of the microphone as it arrived, or <c>null</c> for this PC's sound.</summary>
    public InputLevel? Level { get; }

    /// <inheritdoc/>
    public MicrophoneLevel? Stage => stage;

    /// <inheritdoc/>
    public OutputConnection Output { get; private set; }

    /// <summary>Raised when the capture session ends, with the exception if it failed.</summary>
    public event EventHandler<Exception?>? CaptureStopped;

    /// <inheritdoc/>
    public event EventHandler<CaptureProblem>? ProblemChanged;

    public Task StartAsync()
    {
        if (recorder is not null)
        {
            throw new InvalidOperationException("Capture is already running.");
        }

        if (source == AudioSource.Microphone)
        {
            StartMicrophone();
        }
        else
        {
            StartLoopback();
        }

        return Task.CompletedTask;
    }

    /// <summary>Starts the chosen output, or Windows' default one, in loopback.</summary>
    private void StartLoopback()
    {
        MMDevice? chosen = FindChosen();
        try
        {
            // Shared mode because loopback only exists there: an exclusive-mode stream bypasses the
            // mix we are listening to. Event sync so WASAPI wakes us when a packet is ready rather
            // than us polling for one. Deliberately NOT WithLowLatency(): we buffer seconds of audio before
            // analysing, so minimum-period wake-ups would burn CPU in a tray app for no benefit.
            WasapiRecorderBuilder builder = new WasapiRecorderBuilder().WithLoopbackCapture().WithSharedMode().WithEventSync();
            WasapiRecorder started = Begin((chosen is null ? builder : builder.WithDevice(chosen)).Build());
            endpoint = chosen;
            Output = OutputConnections.FindFor(started.DeviceId);
            log.Record("capture", $"the output is {Output}");
        }
        catch
        {
            chosen?.Dispose();
            throw;
        }
    }

    /// <summary>The device the person chose, or <c>null</c> for Windows' default: none was chosen, or the one chosen is not plugged in, which the log
    /// says (the default stands in for it until it is back). The caller disposes it.</summary>
    private MMDevice? FindChosen()
    {
        if (chosenDeviceId is null)
        {
            return null;
        }

        using var enumerator = new MMDeviceEnumerator();
        MMDevice? chosen = AudioDevices.FindActive(enumerator, source, chosenDeviceId);
        if (chosen is null)
        {
            string kind = source == AudioSource.Microphone ? "microphone" : "output";
            log.Record("capture", $"the chosen {kind} is not available; using Windows' default");
        }

        return chosen;
    }

    /// <summary>Starts the chosen microphone, or the default one, raw when it can be and without Windows' processing otherwise, and says which in
    /// the log.</summary>
    private void StartMicrophone()
    {
        MMDevice device = FindChosen() ?? DefaultMicrophone();
        try
        {
            bool rawSupported = device.Properties.TryGetValue(RawProcessingSupported, out bool supported) && supported;
            (_, bool raw) = MicrophoneStart.Run(rawSupported && processingAsked == MicrophoneProcessing.Raw, wantRaw =>
            {
                WasapiRecorderBuilder builder = new WasapiRecorderBuilder().WithDevice(device).WithSharedMode().WithEventSync();
                return Begin(wantRaw ? builder.WithRawMode().Build() : builder.Build());
            });
            Processing = raw ? "raw" : "Windows";
            endpoint = device;
            string how = raw ? "raw" : "with Windows' processing";
            log.Record("capture", $"the microphone is captured {how}{(rawSupported ? string.Empty : " (raw is not offered)")}");
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    private static MMDevice DefaultMicrophone()
    {
        (DataFlow flow, Role role) = AudioDevices.EndpointOf(AudioSource.Microphone);
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.GetDefaultAudioEndpoint(flow, role);
    }

    /// <summary>Takes a built recorder as this session's and starts it; one that does not start is let go, so a second try starts clean.</summary>
    private WasapiRecorder Begin(WasapiRecorder built)
    {
        try
        {
            SourceFormat = built.WaveFormat;
            DeviceName = built.DeviceFriendlyName;
            lock (gate)
            {
                resampler = new MonoResampler(built.WaveFormat, buffer.SampleRate);
                silence = source == AudioSource.Microphone ? new SilenceWatch(buffer.SampleRate) : null;
            }

            built.DataAvailable += OnDataAvailable;
            built.RecordingStopped += OnRecordingStopped;
            recorder = built;
            built.StartRecording();
            return built;
        }
        catch
        {
            recorder = null;
            built.DataAvailable -= OnDataAvailable;
            built.RecordingStopped -= OnRecordingStopped;
            built.Dispose();
            throw;
        }
    }

    private void OnDataAvailable(
        ReadOnlySpan<byte> data, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        long now = Environment.TickCount64;
        bool? silentNow = null;

        // DataDiscontinuity is deliberately ignored: it flags glitches of a few milliseconds, which
        // key and tempo estimation over many seconds shrug off. Real breaks in the music - pauses,
        // track changes - arrive as gaps or as silence, and ListeningBuffer handles those.
        lock (gate)
        {
            if (resampler is null)
            {
                return;
            }

            bool flaggedSilent = flags.HasFlag(AudioClientBufferFlags.Silent);
            ReadOnlySpan<float> mono = resampler.Process(data, silent: flaggedSilent);
            if (silence is { } watch && (flaggedSilent ? watch.AddSilent(mono.Length) : watch.Add(mono)))
            {
                silentNow = watch.IsSilent;
            }

            Level?.Add(mono);

            // The packet's own time times the light; `now` is what the gap and silence rules read. A microphone's sound first goes through the
            // stage that gates it and brings it to a music level (what was measured above is what arrived, before it).
            if (stage is null)
            {
                buffer.Append(mono, now, qpcPosition);
            }
            else
            {
                ReadOnlySpan<float> heard = stage.Process(mono, qpcPosition, out long? firstSampleQpc);
                buffer.Append(heard, now, firstSampleQpc);
            }
        }

        if (silentNow is { } silent)
        {
            ProblemChanged?.Invoke(this, silent ? CaptureProblem.MicrophoneSilent : CaptureProblem.None);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e) =>
        CaptureStopped?.Invoke(this, e.Exception);

    public async ValueTask DisposeAsync()
    {
        WasapiRecorder? toDispose = recorder;
        recorder = null;
        if (toDispose is null)
        {
            return;
        }

        toDispose.DataAvailable -= OnDataAvailable;
        toDispose.RecordingStopped -= OnRecordingStopped;

        try
        {
            toDispose.StopRecording();
        }
        catch (Exception)
        {
            // Stopping an already-dead session is not interesting; disposal still has to happen.
        }

        await toDispose.DisposeAsync().ConfigureAwait(false);
        endpoint?.Dispose();
        endpoint = null;

        lock (gate)
        {
            resampler = null;
            silence = null;
        }
    }
}

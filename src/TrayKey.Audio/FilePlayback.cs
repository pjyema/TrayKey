// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TrayKey.Core.Playback;

namespace TrayKey.Audio;

/// <summary>Plays a file through Windows' default output with NAudio's <see cref="WasapiPlayer"/> (the successor to its obsolete <c>WasapiOut</c>)
/// in shared mode over the reader <see cref="AudioFileOpener"/> gives. A seek sets the reader's time, never its byte position (which need
/// not land on a frame). A stop
/// that carries an exception is an end like any other: <see cref="PlaybackEnded"/> is raised, so a lost device never leaves the player "playing",
/// and the output is made again on the next <see cref="Play"/>. An output is bound to the device it was made on: when Windows' default output has
/// changed since (a headset went away or came back) or the output stopped with an error, the next Play builds a new one on the default device
/// from the same place in the song, where an output kept would ask a device that is gone and the song would stop at once.
/// An output can also stop answering without saying so (the audio engine was reset under it, with the same device still the default): it
/// is "playing", Windows has a session for it, and the song never moves. So a Play is watched for <see cref="StallMilliseconds"/>; if the
/// position has not moved, the song is opened again at the same place on a new output, once, and if that does not move either the song ends
/// like any other stop and the log says what the device looked like.</summary>
public sealed class FilePlayback : IFilePlayback
{
    /// <summary>How long after a Play the song must have moved. A healthy output moves it by the time itself; a Bluetooth headset can take a
    /// second to begin.</summary>
    internal const int StallMilliseconds = 1500;

    /// <summary>How far the position must have moved for the output to count as answering: a fifth of what a healthy one moves.</summary>
    internal const double MinimumProgressSeconds = 0.3;

    private const int LatencyMilliseconds = 100;

    private readonly Action<string, string> log;
    private readonly SynchronizationContext? context = SynchronizationContext.Current;
    private WaveStream? reader;
    private WasapiPlayer? output;
    private string? path;
    private bool disposed;
    private double volume = 1;
    private string? madeOn;         // the default output's endpoint ID when the output was made
    private bool faulted;           // the output stopped with an error: it cannot be played again
    private Timer? watchdog;        // armed by a Play, to see that the song moves
    private double positionAtPlay;
    private int recoveries;         // how many times a stall has been answered since the person last pressed Play

    /// <param name="log">Where a line goes when the output stops with an error or is made again (category and text, never a file's name).</param>
    public FilePlayback(Action<string, string>? log = null) => this.log = log ?? ((_, _) => { });

    public event EventHandler? PlaybackEnded;

    public double Position => reader?.CurrentTime.TotalSeconds ?? 0;

    public double Duration => reader?.TotalTime.TotalSeconds ?? 0;

    public bool IsPlaying => output?.PlaybackState == PlaybackState.Playing;

    /// <summary>The session's volume, the one Windows' mixer shows for this app: set again after every <see cref="Open"/>, which makes a new
    /// output.</summary>
    public double Volume
    {
        get => volume;
        set
        {
            volume = Math.Clamp(value, 0, 1);
            ApplyToOutput();
        }
    }

    public void Open(string path)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Release();
        this.path = path;
        reader = AudioFileOpener.Open(path, requestFloat: false);
        MakeOutput();
    }

    /// <summary>Builds an output on Windows' default device over the reader, wherever the reader is now.</summary>
    private void MakeOutput()
    {
        string? device = DefaultOutputId();
        WasapiPlayer made = new WasapiPlayerBuilder().WithSharedMode().WithLatency(LatencyMilliseconds).Build();
        try
        {
            made.PlaybackStopped += OnStopped;
            made.Init(reader!);
        }
        catch
        {
            made.PlaybackStopped -= OnStopped;
            made.Dispose();
            throw;
        }

        output = made;
        madeOn = device;
        faulted = false;
        ApplyToOutput();
    }

    /// <summary>The endpoint ID of Windows' default output, or <c>null</c> when there is none or Windows will not say.</summary>
    private static string? DefaultOutputId()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return device.ID;
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Whether an output made on <paramref name="madeOn"/> must be made again before it plays: it stopped with an error, or the default
    /// output is another device now (or none).</summary>
    internal static bool NeedsNewOutput(bool faulted, string? madeOn, string? defaultNow) =>
        faulted || !string.Equals(madeOn, defaultNow, StringComparison.Ordinal);

    /// <summary>Whether an output that is playing has stalled: the song is where it was a moment after Play, give or take what a seek by the
    /// person could not explain.</summary>
    internal static bool HasStalled(bool playing, double positionAtPlay, double positionNow) =>
        playing && Math.Abs(positionNow - positionAtPlay) < MinimumProgressSeconds;

    /// <summary>Gives the output the volume. A device that went away makes Windows refuse; the song then ends by its own event, so a refusal
    /// is not worth an error in whatever moved the slider.</summary>
    private void ApplyToOutput()
    {
        try
        {
            if (output is not null)
            {
                output.Volume = (float)volume;
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // The device is gone: PlaybackEnded says so.
        }
    }

    public void Play()
    {
        recoveries = 0;
        StartPlaying();
    }

    private void StartPlaying()
    {
        if (output is null)
        {
            return;
        }

        try
        {
            if (NeedsNewOutput(faulted, madeOn, DefaultOutputId()))
            {
                log("playback", "making the output again: " + (faulted ? "it stopped with an error" : "the default output changed"));
                ReplaceOutput();
            }

            output!.Play();
            Watch();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // No device to play on, or Windows refuses it: the song ends here like any other stop, and the next Play tries again.
            log("playback", "could not start the output: " + Describe(exception));
            faulted = true;
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ReplaceOutput()
    {
        if (output is { } old)
        {
            old.PlaybackStopped -= OnStopped;
            old.Dispose();
            output = null;
        }

        MakeOutput();
    }

    /// <summary>Starts the wait after which the song must have moved.</summary>
    private void Watch()
    {
        StopWatching();
        positionAtPlay = Position;
        watchdog = new Timer(_ => OnWatchdog(), null, StallMilliseconds, Timeout.Infinite);
    }

    private void StopWatching()
    {
        watchdog?.Dispose();
        watchdog = null;
    }

    /// <summary>The wait is over, on a pool thread: the check goes to the thread that made the player, which is the one that drives it.</summary>
    private void OnWatchdog()
    {
        if (context is null)
        {
            CheckProgress();
        }
        else
        {
            context.Post(_ => CheckProgress(), null);
        }
    }

    private void CheckProgress()
    {
        WasapiPlayer? current = output;
        if (disposed || current is null || !HasStalled(IsPlaying, positionAtPlay, Position))
        {
            return;
        }

        log("playback", $"the output has not moved the song in {StallMilliseconds} ms: {DescribeDevice()}");
        if (recoveries >= 1)
        {
            // The new one did not move it either: it is not the output's fault alone, and a "playing" button over silence helps nobody.
            log("playback", "it did not move after the song and the output were opened again: the song ends here");
            StopWatching();
            faulted = true;
            current.Pause();
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
            return;
        }

        recoveries++;
        try
        {
            Reopen();
            log("playback", "the song and the output were opened again at the same place");
            StartPlaying();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log("playback", "could not open the song again: " + Describe(exception));
            faulted = true;
            StopWatching();
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The song and the output made again from the same place. The old ones are let go on a pool thread: stopping an output waits for its
    /// thread, and a stalled one is exactly the kind that might not come back.</summary>
    private void Reopen()
    {
        double at = Position;
        WasapiPlayer? oldOutput = output;
        WaveStream? oldReader = reader;
        if (oldOutput is not null)
        {
            oldOutput.PlaybackStopped -= OnStopped;
        }

        output = null;
        reader = null;
        _ = Task.Run(
            () =>
            {
                try
                {
                    oldOutput?.Dispose();
                    oldReader?.Dispose();
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    log("playback", "the old output would not close: " + Describe(exception));
                }
            },
            CancellationToken.None);

        reader = AudioFileOpener.Open(path!, requestFloat: false);
        reader.CurrentTime = TimeSpan.FromSeconds(Math.Clamp(at, 0, Math.Max(0, Duration - 0.05)));
        MakeOutput();
    }

    /// <summary>What Windows says of the output the song should be on, for the log: its name, whether it is muted and how loud. Never
    /// throws.</summary>
    private static string DescribeDevice()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            AudioEndpointVolume volume = device.AudioEndpointVolume;
            return $"default output \"{device.FriendlyName}\", muted {volume.Mute}, volume {volume.MasterVolumeLevelScalar:F2}";
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException)
        {
            return "no default output";
        }
    }

    private static string Describe(Exception exception) => $"{exception.GetType().Name} 0x{exception.HResult:X8}";

    public void Pause()
    {
        StopWatching();
        output?.Pause();
    }

    public void Seek(double seconds)
    {
        if (reader is not null)
        {
            reader.CurrentTime = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, Math.Max(0, Duration - 0.05)));
            if (watchdog is not null)
            {
                Watch();        // a seek is movement the output did not make: the wait starts again from where it landed
            }
        }
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        // Pause does not raise this; a stop does: the end of the song, or an error from the device.
        StopWatching();
        if (e.Exception is { } exception)
        {
            faulted = true;
            log("playback", "the output stopped with an error: " + Describe(exception));
        }

        PlaybackEnded?.Invoke(this, EventArgs.Empty);
    }

    private void Release()
    {
        StopWatching();
        if (output is { } old)
        {
            old.PlaybackStopped -= OnStopped;
            old.Dispose();
            output = null;
        }

        reader?.Dispose();
        reader = null;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Release();
    }
}

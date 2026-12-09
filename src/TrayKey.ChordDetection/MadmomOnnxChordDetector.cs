// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.ML.OnnxRuntime;
using TrayKey.Core.Chords;
using TrayKey.KeyDetection;

namespace TrayKey.ChordDetection;

/// <summary>
/// madmom's 2016 chord network (Korzeniowski and Widmer, "A Fully Convolutional Deep Auditory Model for Musical Chord Recognition", MLSP 2016),
/// exported to two ONNX graphs by
/// <c>tools/models/export-madmom-chords.py</c>: the front end, audio at 22,050 Hz to spectrogram frames of 113 bands, and the network with the CRF's
/// observation weights, 23 frames to a score for each of 25 chords. <see cref="ChordOffline"/> builds each window.
/// </summary>
/// <remarks>
/// One thread each way, as the key's models. Its weights are CC BY-NC-SA 4.0 (docs/LICENSES.md, section 3a).
/// Not thread-safe: it reuses one input buffer between calls, and belongs to the one analysis that uses it.
/// </remarks>
public sealed class MadmomOnnxChordDetector : IChordDetector, IDisposable
{
    /// <summary>The graphs' input rate: the frames and the filterbank assume it.</summary>
    public const int ModelSampleRate = 22050;

    private readonly InferenceSession frontEnd;
    private readonly InferenceSession network;
    private readonly RunOptions runOptions = new();
    private readonly string[] frontEndInput;
    private readonly string[] frontEndOutput;
    private readonly string[] networkInput;
    private readonly string[] networkOutput;
    private float[] audioBuffer = [];
    private float[] windowBuffer = [];

    /// <param name="model">What <c>ModelLocator.TryReadChordModel</c> read and checked. The CRF is not used here: <see cref="ChordOffline.Decode"/>
    /// reads it.</param>
    public MadmomOnnxChordDetector(ChordModelData model)
    {
        ArgumentNullException.ThrowIfNull(model);

        // Through the one place that opens a session, so the runtime's own telemetry is off before the first.
        frontEnd = OnnxRuntimeSetup.Default.OpenSession(model.FrontEnd);
        try
        {
            network = OnnxRuntimeSetup.Default.OpenSession(model.Network);
        }
        catch
        {
            // A constructor that throws is never disposed: the first session's native memory would wait for the finalizer.
            frontEnd.Dispose();
            throw;
        }

        frontEndInput = [frontEnd.InputMetadata.Keys.First()];
        frontEndOutput = [frontEnd.OutputMetadata.Keys.First()];
        networkInput = [network.InputMetadata.Keys.First()];
        networkOutput = [network.OutputMetadata.Keys.First()];
    }

    public int SampleRate => ModelSampleRate;

    public int FrameSamples => 4096;

    public int HopSamples => 2205;

    public int Bands => 113;

    public int Field => 23;

    public float[] Frames(ReadOnlySpan<float> audio)
    {
        if (audio.Length < FrameSamples)
        {
            return [];
        }

        if (audioBuffer.Length < audio.Length)
        {
            audioBuffer = new float[audio.Length];
        }

        audio.CopyTo(audioBuffer);
        using OrtValue input = OrtValue.CreateTensorValueFromMemory(
            OrtMemoryInfo.DefaultInstance, audioBuffer.AsMemory(0, audio.Length), [1, audio.Length]);
        using IDisposableReadOnlyCollection<OrtValue> results = frontEnd.Run(runOptions, frontEndInput, [input], frontEndOutput);
        ReadOnlySpan<float> frames = results[0].GetTensorDataAsSpan<float>();
        if (frames.Length % Bands != 0)
        {
            throw new InvalidOperationException(
                $"The chord front end returned {frames.Length} values, not whole frames of {Bands} bands. Wrong model file?");
        }

        return frames.ToArray();
    }

    public float[] Score(ReadOnlySpan<float> windows)
    {
        int size = Field * Bands;
        if (windows.Length % size != 0)
        {
            throw new ArgumentException(
                $"Windows are {Field} frames of {Bands} bands: {windows.Length} values are not whole windows.", nameof(windows));
        }

        int count = windows.Length / size;
        if (count == 0)
        {
            return [];
        }

        if (windowBuffer.Length < windows.Length)
        {
            windowBuffer = new float[windows.Length];
        }

        windows.CopyTo(windowBuffer);
        using OrtValue input = OrtValue.CreateTensorValueFromMemory(
            OrtMemoryInfo.DefaultInstance, windowBuffer.AsMemory(0, windows.Length), [count, Field, Bands]);
        using IDisposableReadOnlyCollection<OrtValue> results = network.Run(runOptions, networkInput, [input], networkOutput);
        ReadOnlySpan<float> scores = results[0].GetTensorDataAsSpan<float>();
        if (scores.Length != count * ChordClasses.Count)
        {
            throw new InvalidOperationException(
                $"The chord network returned {scores.Length} scores for {count} windows; expected {count * ChordClasses.Count}. Wrong model file?");
        }

        return scores.ToArray();
    }

    public void Dispose()
    {
        frontEnd.Dispose();
        network.Dispose();
        runOptions.Dispose();
    }
}

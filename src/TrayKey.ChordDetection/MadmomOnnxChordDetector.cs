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
/// observation weights, 23 frames to a score for each of 25 chords.
/// </summary>
/// <remarks>
/// Only for comparing: the app reads chords with <see cref="TrayKeyOnnxChordDetector"/>. One thread, as the key's models. Its weights are
/// CC BY-NC-SA 4.0 (docs/LICENSES.md, section 3a).
/// Not thread-safe: it reuses its buffers between calls, and belongs to the one analysis that uses it.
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
    private readonly float[] spectrogram;
    private readonly float[] windows;

    /// <param name="model">What <c>ModelLocator.TryReadMadmomChordModel</c> read and checked. The CRF is not used here:
    /// <see cref="ChordOffline.Decode"/> reads it.</param>
    public MadmomOnnxChordDetector(MadmomChordModelData model)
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
        spectrogram = new float[(WindowFrames + Field - 1) * Bands];
        windows = new float[WindowFrames * Field * Bands];
    }

    public int SampleRate => ModelSampleRate;

    public int FrameSamples => 4096;

    public int HopSamples => 2205;

    public int WindowFrames => 256 + Field - 1;

    public int EdgeFrames => Field / 2;

    /// <summary>Spectrogram bands in a frame.</summary>
    private const int Bands = 113;

    /// <summary>Frames the network reads to label the one in the middle.</summary>
    private const int Field = 23;

    public ChordFrames Score(ReadOnlySpan<float> audio)
    {
        int frames = ChordWindow.Frames(this, audio.Length);

        // Its two graphs are run a whole window at a time: what a short file lacks of one is silence, and its answer is dropped.
        var whole = new float[((WindowFrames - 1) * HopSamples) + FrameSamples];
        audio.CopyTo(whole);

        // The network labels the middle of 23 frames, so the spectrogram gets 11 frames of silence before it and after it: zeros, as madmom fills
        // what a file's first and last frames are missing.
        int frame = Field * Bands;
        Array.Clear(spectrogram);
        Run(frontEnd, frontEndInput, frontEndOutput, whole, [1, whole.Length], WindowFrames * Bands).CopyTo(spectrogram.AsSpan(EdgeFrames * Bands));
        for (int i = 0; i < WindowFrames; i++)
        {
            spectrogram.AsSpan(i * Bands, frame).CopyTo(windows.AsSpan(i * frame));
        }

        float[] scores = Run(network, networkInput, networkOutput, windows, [WindowFrames, Field, Bands], WindowFrames * ChordClasses.Count);
        return new ChordFrames(scores[..(frames * ChordClasses.Count)], []);
    }

    private float[] Run(InferenceSession session, string[] input, string[] output, ReadOnlySpan<float> values, long[] shape, int expected)
    {
        using OrtValue tensor = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, values.ToArray().AsMemory(), shape);
        using IDisposableReadOnlyCollection<OrtValue> results = session.Run(runOptions, input, [tensor], output);
        ReadOnlySpan<float> found = results[0].GetTensorDataAsSpan<float>();
        return found.Length == expected
            ? found.ToArray()
            : throw new InvalidOperationException(
                $"The chord model returned {found.Length} values where {expected} were expected. Wrong model file?");
    }

    public void Dispose()
    {
        frontEnd.Dispose();
        network.Dispose();
        runOptions.Dispose();
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.ML.OnnxRuntime;
using TrayKey.Core.Chords;
using TrayKey.Core.Music;
using TrayKey.KeyDetection;

namespace TrayKey.ChordDetection;

/// <summary>
/// TrayKey's own chord network, one ONNX graph from audio at 22,050 Hz to two answers for each tenth of a second: the 25 chords and the 24 keys of
/// the music around it. How it was trained is in <c>tools/models/train-chords</c>.
/// </summary>
/// <remarks>One thread, as the key's models. Not thread-safe: it belongs to the one analysis that uses it.</remarks>
public sealed class TrayKeyOnnxChordDetector : IChordDetector, IDisposable
{
    /// <summary>The graph's input rate: the spectrogram inside it assumes it.</summary>
    public const int ModelSampleRate = 22050;

    private static readonly string[] Input = ["audio"];
    private static readonly string[] Outputs = ["chords", "keys"];

    private readonly InferenceSession session;
    private readonly RunOptions runOptions = new();
    private readonly float[] window;

    /// <param name="model">What <c>ModelLocator.TryReadChordModel</c> read and checked. The CRF is not used here: <see cref="ChordOffline.Decode"/>
    /// reads it.</param>
    public TrayKeyOnnxChordDetector(ChordModelData model)
    {
        ArgumentNullException.ThrowIfNull(model);

        // Through the one place that opens a session, so the runtime's own telemetry is off before the first.
        session = OnnxRuntimeSetup.Default.OpenSession(model.Network);
        window = new float[((WindowFrames - 1) * HopSamples) + FrameSamples];
    }

    public int SampleRate => ModelSampleRate;

    public int FrameSamples => 16384;

    public int HopSamples => 2205;

    public int WindowFrames => 300;

    public int EdgeFrames => 50;

    public ChordFrames Score(ReadOnlySpan<float> audio)
    {
        int frames = ChordWindow.Frames(this, audio.Length);

        // The network takes the frames two by two, so an odd one out is followed by a frame that ends in silence, whose answer is dropped.
        int given = frames + (frames % 2);
        Memory<float> samples = window.AsMemory(0, ((given - 1) * HopSamples) + FrameSamples);
        audio.CopyTo(samples.Span);
        samples.Span[audio.Length..].Clear();
        using OrtValue input = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, samples, [1, samples.Length]);
        using IDisposableReadOnlyCollection<OrtValue> results = session.Run(runOptions, Input, [input], Outputs);
        return new ChordFrames(Read(results[0], frames, given, ChordClasses.Count), Read(results[1], frames, given, MusicalKey.Count));
    }

    private static float[] Read(OrtValue result, int frames, int given, int classes)
    {
        ReadOnlySpan<float> values = result.GetTensorDataAsSpan<float>();
        return values.Length == given * classes
            ? values[..(frames * classes)].ToArray()
            : throw new InvalidOperationException(
                $"The chord model returned {values.Length} values where {given * classes} were expected. Wrong model file?");
    }

    public void Dispose()
    {
        session.Dispose();
        runOptions.Dispose();
    }
}

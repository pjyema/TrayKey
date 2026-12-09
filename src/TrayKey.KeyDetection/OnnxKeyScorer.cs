// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.ML.OnnxRuntime;

namespace TrayKey.KeyDetection;

/// <summary>Runs a key network's ONNX graph on a window of mono audio and reads its 24 scores back in the canonical key order: the part
/// <see cref="SKeyOnnxKeyDetector"/> and
/// <see cref="MadmomOnnxKeyDetector"/> share, each keeping what is its own (model file, label map, checks on the window). It borrows the
/// session and the run options, which the detector that made them disposes. Not thread-safe: it reuses one input buffer between calls,
/// which grows to the longest window it has been given.</summary>
internal sealed class OnnxKeyScorer(InferenceSession session, RunOptions runOptions, int[] modelIndexToCanonical, string modelName)
{
    private readonly string[] inputNames = [session.InputMetadata.Keys.First()];
    private readonly string[] outputNames = [session.OutputMetadata.Keys.First()];
    private float[] input = [];

    /// <summary>Scores <paramref name="monoSamples"/>. False, with no scores, when the graph gives a score that is not a number.</summary>
    /// <exception cref="InvalidOperationException">The graph did not return 24 scores: the wrong model file.</exception>
    public bool TryScore(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        scores = null;

        // The window reaches the graph through a buffer kept between calls, pinned, not copied again: a new array per analysis was 1.3 MB
        // for a 15 s window, a large-object-heap allocation every few seconds and a gen-2 collection for every four analyses.
        if (input.Length < monoSamples.Length)
        {
            input = new float[monoSamples.Length];
        }

        monoSamples.CopyTo(input);
        using OrtValue audio = OrtValue.CreateTensorValueFromMemory(
            OrtMemoryInfo.DefaultInstance, input.AsMemory(0, monoSamples.Length), [1, monoSamples.Length]);
        using IDisposableReadOnlyCollection<OrtValue> results = session.Run(runOptions, inputNames, [audio], outputNames);

        ReadOnlySpan<float> raw = results[0].GetTensorDataAsSpan<float>();
        if (raw.Length != MusicalKey.Count)
        {
            throw new InvalidOperationException(
                $"{modelName} returned {raw.Length} scores; expected {MusicalKey.Count}. Wrong model file?");
        }

        var canonical = new float[MusicalKey.Count];
        for (int modelIndex = 0; modelIndex < raw.Length; modelIndex++)
        {
            float score = raw[modelIndex];
            if (float.IsNaN(score) || float.IsInfinity(score))
            {
                // Degenerate input the silence check did not catch; report "no reading" rather than letting a NaN poison the
                // smoothing accumulator downstream.
                return false;
            }

            canonical[modelIndexToCanonical[modelIndex]] = score;
        }

        scores = new KeyScores(canonical);
        return true;
    }
}

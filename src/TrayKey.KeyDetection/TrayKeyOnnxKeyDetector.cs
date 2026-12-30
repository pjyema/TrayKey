// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;

namespace TrayKey.KeyDetection;

/// <summary>Key detection using TrayKey's own networks, in one ONNX graph: a small transposition-equivariant network trained for live windows, and
/// S-KEY's network fine-tuned with labelled songs (<c>tools/models/train-key</c>; what it gains: <c>docs/research/key.md</c>).</summary>
/// <remarks>
/// The graph holds both front ends and the fusion of the two answers, so it takes raw mono PCM at exactly 22,050 Hz and does its own
/// normalising: do not pre-normalise. Its 24 outputs are probabilities in the app's own key order, so it has no label file. Not
/// thread-safe: it reuses one input buffer between calls.
/// </remarks>
public sealed class TrayKeyOnnxKeyDetector : IKeyDetector
{
    /// <summary>The graph's input rate: its frames and filters assume it.</summary>
    public const int ModelSampleRate = 22050;

    /// <summary>The shortest window it was trained on, and the shortest S-KEY's part can read.</summary>
    public const double MinimumSeconds = 3.0;

    private readonly InferenceSession session;
    private readonly RunOptions runOptions = new();
    private readonly OnnxKeyScorer scorer;
    private readonly string identity;

    /// <summary>A detector from the model's bytes: <see cref="ModelLocator"/> gives it the ones it checked against <see cref="KnownModels"/>,
    /// so what is loaded is what was checked.</summary>
    public TrayKeyOnnxKeyDetector(byte[] model)
    {
        ArgumentNullException.ThrowIfNull(model);

        session = OnnxRuntimeSetup.Default.OpenSession(model);
        scorer = new OnnxKeyScorer(session, runOptions, [.. Enumerable.Range(0, MusicalKey.Count)], "TrayKey's key graph");
        identity = $"{Name} {Convert.ToHexString(SHA256.HashData(model))[..12]}";
    }

    public string Name => "TrayKey (ONNX)";

    public string Identity => identity;

    public int RequiredSampleRate => ModelSampleRate;

    public int MinimumSampleCount => (int)(ModelSampleRate * MinimumSeconds);

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        scores = null;
        if (monoSamples.Length < MinimumSampleCount || SignalLevel.IsSilent(monoSamples))
        {
            return false;
        }

        return scorer.TryScore(monoSamples, out scores);
    }

    public void Dispose()
    {
        session.Dispose();
        runOptions.Dispose();
    }
}

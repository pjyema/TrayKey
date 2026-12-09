// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;

namespace TrayKey.KeyDetection;

/// <summary>Key detection using Deezer's S-KEY model (ICASSP 2025, arXiv:2501.12907) via ONNX Runtime.</summary>
/// <remarks>
/// The exported graph contains its own preprocessing (peak normalisation, VQT/dB conversion, frequency cropping), so this class feeds it
/// <b>raw mono PCM at exactly 22,050 Hz</b> and does no spectral work of its own: do not add a constant-Q transform or pre-normalise, both
/// would be applied twice. The model emits one global key for whatever window it is given; per its model card its softmax is <b>not</b>
/// calibrated confidence, so the scores feed the smoothing layer rather than the UI. Not thread-safe: it reuses one input buffer between calls.
/// </remarks>
public sealed class SKeyOnnxKeyDetector : IKeyDetector
{
    /// <summary>S-KEY's required input rate. Not negotiable: the VQT in the graph assumes it.</summary>
    public const int ModelSampleRate = 22050;

    /// <summary>The model card's stated minimum. Shorter buffers are rejected upstream.</summary>
    public const double MinimumSeconds = 3.0;

    private readonly InferenceSession session;
    private readonly RunOptions runOptions = new();
    private readonly OnnxKeyScorer scorer;
    private readonly string identity;

    /// <summary>A detector from the bytes of the model and of its label file, which <paramref name="labelsName"/> names in a message.
    /// <see cref="ModelLocator"/> gives it the bytes it checked against <see cref="KnownModels"/>, so the file is read once and what is loaded is
    /// what was checked.</summary>
    public SKeyOnnxKeyDetector(byte[] model, byte[] labels, string labelsName = "skey-keys.json")
    {
        ArgumentNullException.ThrowIfNull(model);
        int[] modelIndexToCanonical = SKeyLabelMap.FromBytes(labels, labelsName);

        session = OnnxRuntimeSetup.Default.OpenSession(model);
        scorer = new OnnxKeyScorer(session, runOptions, modelIndexToCanonical, "S-KEY");
        identity = $"{Name} {Convert.ToHexString(SHA256.HashData(model))[..12]}";
    }

    /// <summary>The ONNX Runtime version the detector runs on, for evaluation reports: an answer can differ in its last bits
    /// between versions and between CPUs, which is enough to flip a window on the edge between two keys.</summary>
    public static string RuntimeVersion
    {
        get
        {
            Assembly runtime = typeof(InferenceSession).Assembly;
            string? informational = runtime.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return informational?.Split('+')[0] ?? runtime.GetName().Version?.ToString() ?? "unknown";
        }
    }

    public string Name => "S-KEY (ONNX)";

    public string Identity => identity;

    public int RequiredSampleRate => ModelSampleRate;

    public int MinimumSampleCount => (int)(ModelSampleRate * MinimumSeconds);

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        scores = null;

        if (monoSamples.Length < MinimumSampleCount)
        {
            return false;
        }

        // The graph peak-normalises, so silence would divide by roughly zero and produce NaN.
        // Checking here keeps that failure out of the inference session entirely.
        if (SignalLevel.IsSilent(monoSamples))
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

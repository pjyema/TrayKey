// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;

namespace TrayKey.KeyDetection;

/// <summary>Key detection using madmom's 2018 key network (Korzeniowski and Widmer, "Genre-agnostic key classification with convolutional neural
/// networks", ISMIR 2018), exported to one ONNX graph by <c>tools/models/export-madmom-key.py</c>.</summary>
/// <remarks>
/// The graph holds madmom's front end as well as its network (frames of 185.8 ms every 0.2 s, a Hann window, the logarithmic filterbank of
/// 24 bands per octave from 65 to 2,100 Hz, log10(1 + x)), so, like S-KEY's, it takes raw mono PCM at exactly 22,050 Hz and does no
/// spectral work here; it gives madmom's own key on every track checked (100 of 100, probabilities within 0.003). Unlike S-KEY it does not
/// normalise the level, since madmom was trained on audio as it comes off a record. Its weights are CC BY-NC-SA 4.0
/// (<c>docs/LICENSES.md</c>): the fallback for TrayKey's own networks, optional at run time. Not thread-safe: it reuses one
/// input buffer between calls.
/// </remarks>
public sealed class MadmomOnnxKeyDetector : IKeyDetector
{
    /// <summary>The graph's input rate: its frames and filterbank assume it.</summary>
    public const int ModelSampleRate = 22050;

    /// <summary>The same minimum as S-KEY's, so the two always read the same windows (the network needs 1.6 s).</summary>
    public const double MinimumSeconds = 3.0;

    private readonly InferenceSession session;
    private readonly RunOptions runOptions = new();
    private readonly OnnxKeyScorer scorer;
    private readonly string identity;

    /// <summary>A detector from the bytes of the model and of its label file, which <paramref name="labelsName"/> names in a message; the same
    /// as <see cref="SKeyOnnxKeyDetector(byte[], byte[], string)"/>: the bytes <see cref="ModelLocator"/> checked are the ones loaded.</summary>
    public MadmomOnnxKeyDetector(byte[] model, byte[] labels, string labelsName = "madmom-key-keys.json")
    {
        ArgumentNullException.ThrowIfNull(model);
        int[] modelIndexToCanonical = SKeyLabelMap.FromBytes(labels, labelsName, "madmom");

        session = OnnxRuntimeSetup.Default.OpenSession(model);
        scorer = new OnnxKeyScorer(session, runOptions, modelIndexToCanonical, "The madmom graph");
        identity = $"{Name} {Convert.ToHexString(SHA256.HashData(model))[..12]}";
    }

    public string Name => "madmom (ONNX)";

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

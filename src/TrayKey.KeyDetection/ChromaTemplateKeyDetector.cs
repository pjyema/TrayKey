// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>Key detection with no model: an HPCP-style chroma vector (<see cref="ChromaProfiler"/>) correlated against rotated key-profile
/// templates (Krumhansl-Schmuckler family).</summary>
/// <remarks>
/// The chroma vector is Pearson-correlated against all 24 rotations of a published key-profile pair (<see cref="ChromaKeyProfile"/>) and
/// the correlations become a distribution through a temperature-scaled softmax, so <see cref="KeyTracker"/> smooths it exactly like
/// S-KEY's own. It is the model-less fallback: honestly less accurate than S-KEY, but it needs no download, runs in CI, and is a
/// from-first-principles oracle against S-KEY: if the two disagree in a way ambiguity does not explain, that is a preprocessing bug worth a look.
/// </remarks>
public sealed class ChromaTemplateKeyDetector : IKeyDetector
{
    private readonly ChromaProfiler profiler;
    private readonly double[] majorProfile;
    private readonly double[] minorProfile;
    private readonly ChromaTemplateKeyDetectorOptions options;

    public ChromaTemplateKeyDetector(int sampleRate = 22050, ChromaTemplateKeyDetectorOptions? options = null)
    {
        profiler = new ChromaProfiler(sampleRate);
        this.options = options ?? new ChromaTemplateKeyDetectorOptions();
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(this.options.SoftmaxTemperature, 0);

        (majorProfile, minorProfile) = ChromaKeyProfiles.Get(this.options.Profile);
    }

    public string Name => "Chroma template (no model)";

    public int RequiredSampleRate => profiler.RequiredSampleRate;

    public int MinimumSampleCount => profiler.MinimumSampleCount;

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        scores = null;

        if (!profiler.TryChroma(monoSamples, out double[] chroma))
        {
            return false;
        }

        double[] correlations = Correlate(chroma);
        double[] distribution = Softmax(correlations);

        var canonical = new float[MusicalKey.Count];
        for (int i = 0; i < canonical.Length; i++)
        {
            canonical[i] = (float)distribution[i];
        }

        scores = new KeyScores(canonical);
        return true;
    }

    private double[] Correlate(double[] chroma)
    {
        (double chromaMean, double chromaStd) = ChromaProfiler.MeanAndStd(chroma);
        (double majorMean, double majorStd) = ChromaProfiler.MeanAndStd(majorProfile);
        (double minorMean, double minorStd) = ChromaProfiler.MeanAndStd(minorProfile);

        var correlations = new double[MusicalKey.Count];
        for (int root = 0; root < 12; root++)
        {
            correlations[new MusicalKey(root, KeyMode.Major).Index] =
                Pearson(chroma, chromaMean, chromaStd, majorProfile, majorMean, majorStd, root);
            correlations[new MusicalKey(root, KeyMode.Minor).Index] =
                Pearson(chroma, chromaMean, chromaStd, minorProfile, minorMean, minorStd, root) + options.MinorBias;
        }

        return correlations;
    }

    /// <summary>Pearson correlation between the chroma vector and <paramref name="profile"/> rotated so its tonic (index 0) lands on pitch
    /// class <paramref name="root"/>.</summary>
    private static double Pearson(
        double[] chroma, double chromaMean, double chromaStd,
        double[] profile, double profileMean, double profileStd,
        int root)
    {
        if (chromaStd <= 1e-12 || profileStd <= 1e-12)
        {
            return 0;
        }

        double cross = 0;
        for (int pc = 0; pc < 12; pc++)
        {
            cross += chroma[pc] * profile[((pc - root) % 12 + 12) % 12];
        }

        double covariance = (cross / 12.0) - (chromaMean * profileMean);
        return covariance / (chromaStd * profileStd);
    }

    private double[] Softmax(double[] correlations)
    {
        double max = correlations.Max();
        var exp = new double[correlations.Length];
        double sum = 0;
        for (int i = 0; i < correlations.Length; i++)
        {
            exp[i] = Math.Exp((correlations[i] - max) / options.SoftmaxTemperature);
            sum += exp[i];
        }

        for (int i = 0; i < exp.Length; i++)
        {
            exp[i] /= sum;
        }

        return exp;
    }

    public void Dispose()
    {
        // The profiler holds no unmanaged or disposable state; this exists to satisfy IKeyDetector
        // alongside SKeyOnnxKeyDetector's real InferenceSession.
    }
}

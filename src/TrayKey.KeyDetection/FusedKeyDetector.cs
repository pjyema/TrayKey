// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>Several key models heard as one: each reads the same window and their answers are multiplied, the softmax of the weighted sum of their
/// log-probabilities (plus, optionally, a bias on the twelve minor keys), so a key both models find likely wins over a key one model is
/// sure of and the other rules out.</summary>
/// <remarks>
/// It is one more <see cref="IKeyDetector"/>, so <see cref="KeyTracker"/> and everything after it are unchanged. A model that cannot read
/// a window drops out of that window's product; if none can, there is no reading. Its <see cref="Identity"/> names every model's identity
/// and weight, so a readings cache never mixes two fusions; to sweep weights without re-running the networks, cache each model on its own
/// and fuse the cached ones. It disposes the models it is given unless told otherwise. Not thread-safe, like the models.
/// </remarks>
public sealed class FusedKeyDetector : IKeyDetector
{
    /// <summary>Added to every probability before its logarithm, so a model's hard zero is a strong vote, not a veto.</summary>
    public const float ProbabilityFloor = 1e-6f;

    /// <summary>The fusion the app ran before it had networks of its own, kept to compare against: S-KEY's and madmom's weights and the bias on
    /// the minor keys, fitted by <c>tools/research/fit_fusion.py</c>
    /// on FMAKv2's training songs only (967). Live, it
    /// beat the plain product (1, 1, 0) by +0.0067 pooled over GiantSteps+, GTZAN and FMAKv2-test, and S-KEY alone by +0.041. Weights
    /// under one soften the product of two models, which is overconfident; the bias corrects both models' lean towards major.</summary>
    public const double DefaultSKeyWeight = 0.387;

    /// <inheritdoc cref="DefaultSKeyWeight"/>
    public const double DefaultMadmomWeight = 0.445;

    /// <inheritdoc cref="DefaultSKeyWeight"/>
    public const double DefaultMinorBias = 0.202;

    private readonly IReadOnlyList<(IKeyDetector Model, double Weight)> models;
    private readonly double minorBias;
    private readonly bool ownsModels;
    private readonly double[] logits = new double[MusicalKey.Count];

    public FusedKeyDetector(IReadOnlyList<(IKeyDetector Model, double Weight)> models, double minorBias = 0, bool ownsModels = true)
    {
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0)
        {
            throw new ArgumentException("A fusion needs at least one model.", nameof(models));
        }

        int rate = models[0].Model.RequiredSampleRate;
        if (models.Any(m => m.Model.RequiredSampleRate != rate))
        {
            throw new ArgumentException("Every model must read the same sample rate: they are given the same window.", nameof(models));
        }

        if (models.Any(m => !(m.Weight > 0) || double.IsInfinity(m.Weight)))
        {
            throw new ArgumentException("Every weight must be a positive number.", nameof(models));
        }

        if (!double.IsFinite(minorBias))
        {
            throw new ArgumentException("The minor bias must be a number.", nameof(minorBias));
        }

        this.models = models;
        this.minorBias = minorBias;
        this.ownsModels = ownsModels;
        RequiredSampleRate = rate;
        MinimumSampleCount = models.Min(m => m.Model.MinimumSampleCount);
        Name = string.Join(" + ", models.Select(m => m.Model.Name));
        Identity = "fused: " + string.Join(
            " + ", models.Select(m => FormattableString.Invariant($"{m.Weight:0.###} x {m.Model.Identity}")))
            + (minorBias == 0 ? string.Empty : FormattableString.Invariant($" + {minorBias:0.###} on minor"));
    }

    /// <summary>S-KEY and madmom's network with the fitted weights and bias (<see cref="DefaultSKeyWeight"/>), to compare against.</summary>
    public static FusedKeyDetector Default(IKeyDetector skey, IKeyDetector madmom, bool ownsModels = true) =>
        new([(skey, DefaultSKeyWeight), (madmom, DefaultMadmomWeight)], DefaultMinorBias, ownsModels);

    public string Name { get; }

    public string Identity { get; }

    public int RequiredSampleRate { get; }

    public int MinimumSampleCount { get; }

    public int ModelCount => models.Count;

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        scores = null;
        Array.Clear(logits);
        int heard = 0;
        foreach ((IKeyDetector model, double weight) in models)
        {
            if (!model.TryAnalyze(monoSamples, out KeyScores? own) || own is null)
            {
                continue;
            }

            ReadOnlySpan<float> p = own.AsSpan();
            for (int k = 0; k < logits.Length; k++)
            {
                logits[k] += weight * Math.Log(p[k] + ProbabilityFloor);
            }

            heard++;
        }

        if (heard == 0)
        {
            return false;
        }

        for (int k = MusicalKey.Count / 2; k < logits.Length; k++)
        {
            logits[k] += minorBias;
        }

        // The softmax, from the largest logit so nothing overflows.
        double largest = logits.Max();
        double total = 0;
        for (int k = 0; k < logits.Length; k++)
        {
            logits[k] = Math.Exp(logits[k] - largest);
            total += logits[k];
        }

        var fused = new float[MusicalKey.Count];
        for (int k = 0; k < fused.Length; k++)
        {
            fused[k] = (float)(logits[k] / total);
        }

        scores = new KeyScores(fused);
        return true;
    }

    public void Dispose()
    {
        if (!ownsModels)
        {
            return;
        }

        foreach ((IKeyDetector model, _) in models)
        {
            model.Dispose();
        }
    }
}

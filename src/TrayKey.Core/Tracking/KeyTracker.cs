// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Music;

namespace TrayKey.Core.Tracking;

/// <summary>Turns a stream of noisy per-window key readings into a stable displayed key.</summary>
/// <remarks>
/// Individual readings flicker: on real music the top class wanders between the true key, its relative and its fifth neighbours from one
/// 15 s window to the next, but the true key is nearly always <i>among</i> the top few, so the 24-class distributions are added up over
/// time rather than trusting any single arg-max. Three mechanisms, in order of importance: an exponentially decayed sum of score vectors,
/// weighted by how much <i>new</i> audio each reading covers (windows overlap) and decaying with time, so behaviour does not change with
/// the analysis interval; hysteresis, so that once settled a challenger must lead by
/// <see cref="KeyTrackerOptions.SwitchMargin"/> for <see cref="KeyTrackerOptions.SwitchHoldSeconds"/> before the display changes; and
/// warm-up, where the display follows the evidence leader freely and is marked unsettled, so early guesses neither stick nor masquerade as
/// answers. Probabilities are summed rather than log-probabilities multiplied: a product is sharper, but one confidently wrong window can
/// veto the true key for a long time. Not thread-safe.
/// </remarks>
public sealed class KeyTracker
{
    private readonly KeyTrackerOptions options;
    private readonly DecayingEvidence evidence;
    private readonly double[] reading = new double[MusicalKey.Count];

    private int displayed = -1;
    private int challenger = -1;
    private double challengerSinceSeconds;

    public KeyTracker(KeyTrackerOptions? options = null)
    {
        this.options = options ?? new KeyTrackerOptions();
        this.options.Validate();
        evidence = new DecayingEvidence(MusicalKey.Count, this.options.MemorySeconds, this.options.FullWindowSeconds);
    }

    public KeyTrackerOptions Options => options;

    /// <summary>The latest estimate, or <c>null</c> before the first reading or after a reset.</summary>
    public KeyEstimate? Current { get; private set; }

    /// <summary>Folds in one detector reading.</summary>
    /// <param name="scores">The detector's distribution over the 24 keys.</param>
    /// <param name="nowSeconds">
    /// Time of the reading on any monotonic clock, in seconds. Only differences are used.
    /// </param>
    /// <param name="windowSeconds">Length of the audio the reading was computed from.</param>
    /// <returns>The new estimate; <c>null</c> only if no reading so far has carried any information.</returns>
    public KeyEstimate? Update(KeyScores scores, double nowSeconds, double windowSeconds)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(windowSeconds, 0);

        ReadOnlySpan<float> raw = scores.AsSpan();
        for (int i = 0; i < reading.Length; i++)
        {
            reading[i] = raw[i];
        }

        evidence.Add(reading, nowSeconds, windowSeconds);
        return Current = Decide(nowSeconds);
    }

    /// <summary>Forgets everything. Call when the music changes underneath us - a pause, a track change,
    /// a device change - so the old song's key does not bleed into the new one.</summary>
    public void Reset()
    {
        evidence.Clear();
        displayed = -1;
        challenger = -1;
        Current = null;
    }

    /// <summary>Share of current evidence for a key. For diagnostics and tests.</summary>
    public double Share(MusicalKey key) => evidence.Share(key.Index);

    private KeyEstimate? Decide(double nowSeconds)
    {
        if (evidence.Total <= 0)
        {
            return Current;
        }

        ReadOnlySpan<double> values = evidence.Values;
        int leader = 0;
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] > values[leader])
            {
                leader = i;
            }
        }

        bool settled = evidence.Total >= options.SettledEvidenceSeconds;
        bool wasSettled = Current is { IsSettled: true };

        if (displayed < 0 || !wasSettled)
        {
            // Warm-up, including the reading that first settles: no hysteresis yet. Hysteresis
            // protects a settled answer; applied to a guess made from a few seconds of audio, it
            // is exactly how the display gets stuck on the wrong key.
            displayed = leader;
            challenger = -1;
        }
        else if (options.SwitchesByLikeness)
        {
            SwitchByLikeness(leader);
        }
        else if (leader == displayed)
        {
            challenger = -1;
        }
        else if (evidence.Share(leader) - evidence.Share(displayed) < options.SwitchMargin)
        {
            // Leading, but not convincingly: keep what we have, and make the challenger start
            // over if it ever does pull clear.
            challenger = -1;
        }
        else if (challenger != leader)
        {
            challenger = leader;
            challengerSinceSeconds = nowSeconds;
            if (options.SwitchHoldSeconds <= 0)
            {
                displayed = leader;
                challenger = -1;
            }
        }
        else if (nowSeconds - challengerSinceSeconds >= options.SwitchHoldSeconds)
        {
            displayed = leader;
            challenger = -1;
        }

        MusicalKey key = MusicalKey.FromIndex(displayed);
        double share = evidence.Share(displayed);
        double relativeShare = evidence.Share(key.Relative.Index);

        return new KeyEstimate(key, share, share + relativeShare, settled, evidence.Total);
    }

    /// <summary>The challenger is the evidence's leader or, when that is the key on show, the latest reading's own top key; it takes over at
    /// once if its lead exceeds what the likeness of that reading to the evidence asks for.</summary>
    private void SwitchByLikeness(int leader)
    {
        double sum = 0;
        int top = 0;
        for (int i = 0; i < reading.Length; i++)
        {
            sum += Math.Max(0, reading[i]);
            if (reading[i] > reading[top])
            {
                top = i;
            }
        }

        int candidate = leader != displayed ? leader : top;
        if (candidate == displayed || !(sum > 0) || !double.IsFinite(sum))
        {
            return;
        }

        double likeness = 0;
        for (int i = 0; i < reading.Length; i++)
        {
            likeness += Math.Sqrt(evidence.Share(i) * Math.Max(0, reading[i]) / sum);
        }

        if (evidence.Share(candidate) - evidence.Share(displayed) > (options.LikenessSlope * likeness) - options.LikenessOffset)
        {
            displayed = candidate;
        }
    }
}

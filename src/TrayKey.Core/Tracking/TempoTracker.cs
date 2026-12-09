// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Core.Tracking;

/// <summary>Turns a stream of per-window tempo salience curves into a stable displayed BPM.</summary>
/// <remarks>
/// The same design as <see cref="KeyTracker"/> (decayed accumulation of whole curves, warm-up without hysteresis, then hysteresis once
/// settled) with one difference that matters for tempo: small movements of the peak (127.9, 128.1) are the same tempo measured slightly
/// differently, so the display follows them freely, and only a jump to a <i>different</i> tempo, usually the other octave, has to win its
/// place. Accumulating whole curves is what handles octave ambiguity: every window's curve has peaks at both 87 and 174, and summing lets
/// the consistently stronger one win where picking each window's maximum would flip between them. Not thread-safe.
/// </remarks>
public sealed class TempoTracker
{
    private readonly TempoTrackerOptions options;
    private readonly DecayingEvidence evidence;
    private readonly double[] reading = new double[TempoScores.Count];

    private double? displayedBpm;
    private double? challengerBpm;
    private double challengerSinceSeconds;

    public TempoTracker(TempoTrackerOptions? options = null)
    {
        this.options = options ?? new TempoTrackerOptions();
        this.options.Validate();
        evidence = new DecayingEvidence(TempoScores.Count, this.options.MemorySeconds, this.options.FullWindowSeconds);
    }

    /// <summary>The latest estimate, or <c>null</c> before the first reading or after a reset.</summary>
    public TempoEstimate? Current { get; private set; }

    /// <summary>Folds in one detector reading.</summary>
    public TempoEstimate? Update(TempoScores scores, double nowSeconds, double windowSeconds)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(windowSeconds, 0);
        if (!scores.HasPulse)
        {
            return Current;   // a diagnostic, not evidence
        }

        Sharpen(scores.AsSpan(), reading);
        evidence.Add(reading, nowSeconds, windowSeconds);
        return Current = Decide(nowSeconds);
    }

    /// <summary>Forgets everything, e.g. at a track change.</summary>
    public void Reset()
    {
        evidence.Clear();
        displayedBpm = null;
        challengerBpm = null;
        Current = null;
    }

    /// <summary>Share of evidence within the same-tempo tolerance of <paramref name="bpm"/>.</summary>
    public double ShareNear(double bpm)
    {
        if (evidence.Total <= 0)
        {
            return 0;
        }

        int from = Math.Max(0, (int)Math.Ceiling(TempoScores.IndexOf(bpm * (1 - options.SameTempoTolerance))));
        int to = Math.Min(TempoScores.Count - 1, (int)Math.Floor(TempoScores.IndexOf(bpm * (1 + options.SameTempoTolerance))));
        double sum = 0;
        for (int i = from; i <= to; i++)
        {
            sum += evidence.Values[i];
        }

        return sum / evidence.Total;
    }

    /// <summary>Keeps only what stands above a curve's average, squared. A raw salience curve has a broad
    /// floor (the autocorrelation is never zero), and summing floors would bury the peaks.</summary>
    private static void Sharpen(ReadOnlySpan<double> salience, double[] destination)
    {
        double mean = 0;
        foreach (double value in salience)
        {
            mean += value;
        }

        mean /= salience.Length;
        for (int i = 0; i < destination.Length; i++)
        {
            double above = Math.Max(0, salience[i] - mean);
            destination[i] = above * above;
        }
    }

    private TempoEstimate? Decide(double nowSeconds)
    {
        if (evidence.Total <= 0)
        {
            return Current;
        }

        ReadOnlySpan<double> values = evidence.Values;
        double leaderBpm = TempoScores.BpmAt(TempoCurve.RefinedPeak(values, TempoCurve.ArgMax(values)));
        bool settled = evidence.Total >= options.SettledEvidenceSeconds;
        bool wasSettled = Current is { IsSettled: true };

        if (displayedBpm is not { } shown || !wasSettled || IsSameTempo(leaderBpm, shown))
        {
            // Warm-up, or the same tempo measured a hair differently: follow it.
            displayedBpm = leaderBpm;
            challengerBpm = null;
        }
        else if (ShareNear(leaderBpm) - ShareNear(shown) < options.SwitchMargin)
        {
            challengerBpm = null;
        }
        else if (challengerBpm is not { } challenger || !IsSameTempo(challenger, leaderBpm))
        {
            challengerBpm = leaderBpm;
            challengerSinceSeconds = nowSeconds;
            if (options.SwitchHoldSeconds <= 0)
            {
                displayedBpm = leaderBpm;
                challengerBpm = null;
            }
        }
        else if (nowSeconds - challengerSinceSeconds >= options.SwitchHoldSeconds)
        {
            displayedBpm = leaderBpm;
            challengerBpm = null;
        }

        double bpm = displayedBpm.Value;
        return new TempoEstimate(bpm, ShareNear(bpm), settled, evidence.Total);
    }

    private bool IsSameTempo(double a, double b) => Math.Abs(a - b) <= options.SameTempoTolerance * Math.Min(a, b);
}

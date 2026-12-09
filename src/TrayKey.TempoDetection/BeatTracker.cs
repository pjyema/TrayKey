// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>What a light is told, from the beats a tracker declares as they happen: the last two beats, and the next two expected a period apart
/// after the last. The period is the median of the last four intervals; the stability is how steady they were (one minus five times their
/// spread over their mean, not under 0). The beats expected a period ahead are what the beat evaluation scored (docs/research/tempo-and-beat.md,
/// "The beat light": 3.6 points of CMLt under the tracker's own beats; the stability's 0.1 is the fade's threshold). There is nothing
/// until three beats have been told, and nothing once more than two and a half periods have passed since the last: a tracker that has
/// stopped declaring beats is not predicting any.</summary>
/// <remarks>Not thread-safe: one owner. Sample numbers count from the first sample the stream was given since its last reset, and may be
/// fractional.</remarks>
public sealed class BeatTracker(int sampleRate)
{
    private const int KeptBeats = 5;
    private const int MinimumBeats = 3;
    private const double StalePeriods = 2.5;
    private const double SpreadWeight = 5.0;

    private readonly List<double> beats = [];
    private BeatPrediction current = BeatPrediction.None;
    private double period;

    public void Add(double sample)
    {
        beats.Add(sample);
        if (beats.Count > KeptBeats)
        {
            beats.RemoveAt(0);
        }

        Update();
    }

    public void Reset()
    {
        beats.Clear();
        Update();
    }

    public BeatPrediction PredictionAt(double newestSample) =>
        current.BeatSamples.Count > 0 && newestSample - beats[^1] <= StalePeriods * period ? current : BeatPrediction.None;

    /// <summary>The prediction changes only when a beat is told, which is twice a second at most: it is made then, not every time it is
    /// asked for.</summary>
    private void Update()
    {
        current = BeatPrediction.None;
        if (beats.Count < MinimumBeats)
        {
            return;
        }

        int count = beats.Count - 1;
        var intervals = new double[count];
        for (int i = 0; i < count; i++)
        {
            intervals[i] = beats[i + 1] - beats[i];
        }

        double[] sorted = [.. intervals.Order()];
        period = count % 2 == 1 ? sorted[count / 2] : (sorted[(count / 2) - 1] + sorted[count / 2]) / 2;
        if (period <= 0)
        {
            return;
        }

        double last = beats[^1];
        double mean = intervals.Average();
        double spread = Math.Sqrt(intervals.Sum(interval => (interval - mean) * (interval - mean)) / count) / mean;
        double stability = Math.Max(0, 1.0 - (SpreadWeight * spread));
        current = new BeatPrediction([beats[^2], last, last + period, last + (2 * period)], Found: 2, 60.0 * sampleRate / period, stability);
    }
}

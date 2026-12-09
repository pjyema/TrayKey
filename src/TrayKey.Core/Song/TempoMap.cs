// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>The tempo through a whole song as a few steps a person can read, made from the readings the live path gave (the tempo it showed every few
/// seconds) and the beats the analysis found. It changes only what is shown, never what is detected. The readings jump between octaves (128, 64, 256
/// for the same song) and wobble by a few BPM, so each is folded into the octave of the song's headline tempo, a value is held until a change has
/// lasted, and where the beats say another tempo than the step does the stretch is marked unsure. Nothing is drawn across a gap in the
/// readings.</summary>
/// <param name="Steps">The steps, in order, each at one tempo; those over a stretch the beats disagree with are marked unsure.</param>
/// <param name="Steady">One step, with its unsure stretches, covers nine tenths of the time there is a reading: the tempo does not change.</param>
public sealed record TempoMap(IReadOnlyList<TempoStep> Steps, bool Steady)
{
    /// <summary>A reading is folded by doubling or halving into [headline / √2, headline × √2), the octave round the headline: an octave is the usual
    /// way a tempo is misheard, and a tempo that really is twice the headline is a change of feel the headline would have named.</summary>
    internal const double FoldRatio = 1.4142135623730951;

    /// <summary>A reading within this share of the held tempo is the same tempo (4 %, the tolerance a tempo is judged by).</summary>
    internal const double HoldFraction = 0.04;

    /// <summary>A new step begins only when readings stay out of the held tempo's 4 % for this long: a short wobble is held, a change that lasts is
    /// shown.</summary>
    internal const double ChangeSeconds = 10;

    /// <summary>Steps this close to each other, side by side, are one (2 %).</summary>
    internal const double MergeFraction = 0.02;

    /// <summary>Readings further apart than this have nothing between them: no step runs across the gap, and the lane draws nothing there.</summary>
    internal const double MaximumGapSeconds = 10;

    /// <summary>How long the last reading of a step is taken to hold, when nothing follows it closely: the live path read every 2.5 s, then every
    /// 5.</summary>
    internal const double ReadingHoldSeconds = 5;

    /// <summary>The beats' own tempo is the median gap of the beats this far either side of a moment.</summary>
    internal const double BeatWindowSeconds = 4;

    /// <summary>The beats' tempo needs at least this many beats in its window (so three gaps) to say anything.</summary>
    internal const int FewestBeats = 4;

    /// <summary>The beats' tempo must be this far from the step's (10 %) for a stretch to be unsure: well past the 4 % a tempo is judged by, since
    /// the two detectors often differ by a few percent and, when they truly disagree, it is by a ratio such as 3:4 or 4:3.</summary>
    internal const double UnsureFraction = 0.10;

    /// <summary>A stretch is unsure only when the beats disagree with the step for at least this long. Measured: at 5 s, 21 of 60 constant-tempo
    /// clips had a dashed stretch (a window of beats flickers for a second or two); at 20 s, 11, and a disagreement that lasts the whole clip is
    /// still marked, which is the case worth marking.</summary>
    internal const double UnsureSeconds = 20;

    /// <summary>How often the beats' tempo is looked at, in seconds.</summary>
    internal const double SampleSeconds = 0.5;

    /// <summary>The share of the time with readings one step must cover for the tempo to count as steady.</summary>
    internal const double SteadyShare = 0.9;

    /// <summary>The map for a song: <paramref name="curve"/> is the readings, <paramref name="headlineBpm"/> the song's tempo (the octave they are
    /// folded into), <paramref name="beats"/> the beats in order (none is fine) and <paramref name="durationSeconds"/> the song's length, which the
    /// last step does not run past. An empty map when there is no headline or no reading.</summary>
    public static TempoMap From(IReadOnlyList<TempoPoint> curve, double headlineBpm, IReadOnlyList<double> beats, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(curve);
        ArgumentNullException.ThrowIfNull(beats);
        Reading[] readings = headlineBpm > 0
            ? [.. curve.Where(point => point.Bpm > 0).OrderBy(point => point.AtSeconds)
                .Select(point => new Reading(point.AtSeconds, Fold(point.Bpm, headlineBpm)))]
            : [];
        if (readings.Length == 0)
        {
            return new TempoMap([], Steady: false);
        }

        List<Held> held = Merge(Hold(readings));
        TempoStep[] steps = [.. held.Select((step, index) => Close(step, index + 1 < held.Count ? held[index + 1] : null, durationSeconds))];
        double covered = steps.Sum(step => step.EndSeconds - step.StartSeconds);
        bool steady = covered > 0 && steps.Max(step => step.EndSeconds - step.StartSeconds) >= SteadyShare * covered;
        return new TempoMap([.. steps.SelectMany(step => SplitUnsure(step, beats, headlineBpm))], steady);
    }

    /// <summary><paramref name="bpm"/> doubled or halved into [<paramref name="headline"/> / √2, <paramref name="headline"/> × √2).</summary>
    internal static double Fold(double bpm, double headline)
    {
        double low = headline / FoldRatio, high = headline * FoldRatio;
        while (bpm >= high)
        {
            bpm /= 2;
        }

        while (bpm < low)
        {
            bpm *= 2;
        }

        return bpm;
    }

    /// <summary>The readings as held tempos: each begins at the first reading of a tempo, and a run of readings that leave the held one is dropped
    /// as a wobble unless it lasts <see cref="ChangeSeconds"/>, when it is a step from where it began.</summary>
    private static List<Held> Hold(Reading[] readings)
    {
        var held = new List<Held>();
        var pending = new List<Reading>();
        Held? current = null;
        double previousAt = 0;
        foreach (Reading reading in readings)
        {
            if (current is null || reading.At - previousAt > MaximumGapSeconds)
            {
                pending.Clear();
                current = new Held([reading]);
                held.Add(current);
            }
            else if (Within(reading.Bpm, Median(current.Values), HoldFraction))
            {
                pending.Clear();
                current.Add(reading);
            }
            else
            {
                pending.Add(reading);
                if (reading.At - pending[0].At >= ChangeSeconds)
                {
                    current = new Held(pending);
                    held.Add(current);
                    pending.Clear();
                }
            }

            previousAt = reading.At;
        }

        return held;
    }

    /// <summary>Steps side by side that are within <see cref="MergeFraction"/> of each other are one, with the readings of both.</summary>
    private static List<Held> Merge(List<Held> held)
    {
        var merged = new List<Held>();
        foreach (Held step in held)
        {
            if (merged.Count > 0 && step.Start - merged[^1].LastAt <= MaximumGapSeconds
                && Within(Median(step.Values), Median(merged[^1].Values), MergeFraction))
            {
                merged[^1].Add(step.Readings);
            }
            else
            {
                merged.Add(step);
            }
        }

        return merged;
    }

    /// <summary>A held tempo as a step: it runs to where the next begins when that follows closely, else a little past its last reading.</summary>
    private static TempoStep Close(Held step, Held? next, double durationSeconds)
    {
        double end = next is not null && next.Start - step.LastAt <= MaximumGapSeconds ? next.Start : step.LastAt + ReadingHoldSeconds;
        if (durationSeconds > 0)
        {
            end = Math.Min(end, durationSeconds);
        }

        return new TempoStep(step.Start, Math.Max(step.Start, end), Median(step.Values), Unsure: false);
    }

    /// <summary>The step cut into pieces where the beats say another tempo for at least <see cref="UnsureSeconds"/>: those pieces are unsure,
    /// with the step's own number, since the beats are evidence that it may be wrong and not that something else is right.</summary>
    private static List<TempoStep> SplitUnsure(TempoStep step, IReadOnlyList<double> beats, double headlineBpm)
    {
        var pieces = new List<TempoStep>();
        if (beats.Count < FewestBeats)
        {
            pieces.Add(step);
            return pieces;
        }

        double from = step.StartSeconds;
        double? runStart = null, runLast = null;
        for (double at = step.StartSeconds; at <= step.EndSeconds + 1e-9; at += SampleSeconds)
        {
            double? local = BeatTempoAt(beats, at, headlineBpm);
            if (local is { } bpm && !Within(bpm, step.Bpm, UnsureFraction))
            {
                runStart ??= at;
                runLast = at;
                continue;
            }

            Flush();
        }

        Flush();
        if (from < step.EndSeconds)
        {
            pieces.Add(step with { StartSeconds = from });
        }

        return pieces;

        void Flush()
        {
            if (runStart is { } first && runLast is { } last && last - first + SampleSeconds >= UnsureSeconds)
            {
                double to = Math.Min(step.EndSeconds, last + SampleSeconds);
                if (first > from)
                {
                    pieces.Add(step with { StartSeconds = from, EndSeconds = first });
                }

                pieces.Add(step with { StartSeconds = first, EndSeconds = to, Unsure = true });
                from = to;
            }

            runStart = runLast = null;
        }
    }

    /// <summary>The tempo the beats round <paramref name="seconds"/> say (the median gap of those within <see cref="BeatWindowSeconds"/>), folded the
    /// way the readings are; <c>null</c> with too few beats to say.</summary>
    private static double? BeatTempoAt(IReadOnlyList<double> beats, double seconds, double headlineBpm)
    {
        int first = FirstAtOrAfter(beats, seconds - BeatWindowSeconds);
        int last = first;
        while (last < beats.Count && beats[last] <= seconds + BeatWindowSeconds)
        {
            last++;
        }

        if (last - first < FewestBeats)
        {
            return null;
        }

        double gap = Median([.. Enumerable.Range(first, last - first - 1).Select(i => beats[i + 1] - beats[i])]);
        return gap > 0 ? Fold(60 / gap, headlineBpm) : null;
    }

    private static int FirstAtOrAfter(IReadOnlyList<double> beats, double seconds)
    {
        int low = 0, high = beats.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (beats[middle] < seconds)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static bool Within(double bpm, double held, double fraction) => held > 0 && Math.Abs((bpm / held) - 1) <= fraction;

    private static double Median(IReadOnlyCollection<double> values)
    {
        double[] sorted = [.. values.Order()];
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private readonly record struct Reading(double At, double Bpm);

    /// <summary>A tempo being held: the readings that make it up, in order.</summary>
    private sealed class Held
    {
        private readonly List<Reading> readings;

        public Held(IEnumerable<Reading> first) => readings = [.. first];

        public IReadOnlyList<Reading> Readings => readings;

        public IReadOnlyList<double> Values => [.. readings.Select(reading => reading.Bpm)];

        public double Start => readings[0].At;

        public double LastAt => readings[^1].At;

        public void Add(Reading reading) => readings.Add(reading);

        public void Add(IEnumerable<Reading> more) => readings.AddRange(more);
    }
}

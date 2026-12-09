// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Song;

namespace TrayKey.Evaluation;

/// <summary>Measures how steady a song's chords are from the chords, the beats and the key alone (see <see cref="ChordSteadinessScore"/>).</summary>
public static class ChordSteadiness
{
    private const double FlickerSeconds = 1.0;
    private const double BeatToleranceSeconds = 0.07;
    private const double ShortWithoutBeatsSeconds = 0.5;

    /// <summary>The steadiness of <paramref name="chords"/> in a song of <paramref name="durationSeconds"/> seconds.</summary>
    public static ChordSteadinessScore Of(
        IReadOnlyList<ChordSegment> chords, IReadOnlyList<double> beats, MusicalKey? key, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(chords);
        ArgumentNullException.ThrowIfNull(beats);

        double[] beatTimes = [.. beats.Order()];
        double shortBelow = beatTimes.Length >= 2 ? Median([.. beatTimes.Zip(beatTimes.Skip(1), (a, b) => b - a)]) : ShortWithoutBeatsSeconds;

        int changes = 0, flickers = 0, onBeat = 0;
        for (int i = 1; i < chords.Count; i++)
        {
            if (chords[i].Chord == chords[i - 1].Chord)
            {
                continue;
            }

            changes++;
            bool returns = i + 1 < chords.Count && chords[i + 1].Chord == chords[i - 1].Chord;
            if (returns && chords[i].EndSeconds - chords[i].StartSeconds < FlickerSeconds)
            {
                flickers++;
            }

            if (beatTimes.Length >= 2 && IsOnBeat(chords[i].StartSeconds, beatTimes))
            {
                onBeat++;
            }
        }

        double noChord = chords.Where(segment => segment.Chord is null).Sum(segment => segment.EndSeconds - segment.StartSeconds);
        return new ChordSteadinessScore(
            durationSeconds > 0 ? changes / (durationSeconds / 60) : 0,
            chords.Count == 0 ? 0 : (double)chords.Count(segment => segment.EndSeconds - segment.StartSeconds < shortBelow) / chords.Count,
            changes == 0 ? 0 : (double)flickers / changes,
            beatTimes.Length < 2 ? null : changes == 0 ? 0 : (double)onBeat / changes,
            durationSeconds > 0 ? noChord / durationSeconds : 0,
            DiatonicShare(chords, key),
            changes);
    }

    /// <summary>The measures averaged over tracks (<see cref="ChordSteadinessScore.Changes"/> is the total); a measure that is <c>null</c> for
    /// some tracks is averaged over the others.</summary>
    public static ChordSteadinessScore Mean(IReadOnlyCollection<ChordSteadinessScore> scores) => Combine(scores, values => values.Average());

    /// <summary>The measures' medians over tracks (<see cref="ChordSteadinessScore.Changes"/> is the total).</summary>
    public static ChordSteadinessScore Median(IReadOnlyCollection<ChordSteadinessScore> scores) =>
        Combine(scores, Median);

    private static ChordSteadinessScore Combine(IReadOnlyCollection<ChordSteadinessScore> scores, Func<double[], double> combine)
    {
        ArgumentNullException.ThrowIfNull(scores);
        double Of(Func<ChordSteadinessScore, double> pick) => scores.Count == 0 ? 0 : combine([.. scores.Select(pick)]);
        double? OfKnown(Func<ChordSteadinessScore, double?> pick)
        {
            double[] known = [.. scores.Select(pick).Where(value => value is not null).Select(value => value!.Value)];
            return known.Length == 0 ? null : combine(known);
        }

        return new ChordSteadinessScore(
            Of(score => score.ChangesPerMinute), Of(score => score.ShortShare), Of(score => score.ReturnShare), OfKnown(score => score.OnBeatShare),
            Of(score => score.NoChordShare), OfKnown(score => score.DiatonicShare), scores.Sum(score => score.Changes));
    }

    private static double? DiatonicShare(IReadOnlyList<ChordSegment> chords, MusicalKey? key)
    {
        if (key is not { } tonic)
        {
            return null;
        }

        double total = 0, inKey = 0;
        foreach (ChordSegment segment in chords.Where(segment => segment.Chord is not null))
        {
            double seconds = segment.EndSeconds - segment.StartSeconds;
            total += seconds;
            Core.Chords.Chord chord = segment.Chord!.Value;
            int degree = ((chord.Root - tonic.PitchClass) % 12 + 12) % 12;

            // A degree counts only in the mode its triad has in the key (the minor key's major V is counted too, as the harmonic minor has it).
            bool major = chord.Mode == KeyMode.Major;
            bool diatonic = tonic.Mode == KeyMode.Major
                ? major ? degree is 0 or 5 or 7 : degree is 2 or 4 or 9
                : major ? degree is 3 or 7 or 8 or 10 : degree is 0 or 5 or 7;
            if (diatonic)
            {
                inKey += seconds;
            }
        }

        return total > 0 ? inKey / total : null;
    }

    private static bool IsOnBeat(double at, double[] beats)
    {
        int index = Array.BinarySearch(beats, at);
        index = index < 0 ? ~index : index;
        foreach (int neighbour in new[] { index - 1, index })
        {
            if (neighbour >= 0 && neighbour < beats.Length && Math.Abs(beats[neighbour] - at) <= BeatToleranceSeconds)
            {
                return true;
            }
        }

        // The midpoint between the two beats that enclose the time.
        if (index > 0 && index < beats.Length && Math.Abs(((beats[index - 1] + beats[index]) / 2) - at) <= BeatToleranceSeconds)
        {
            return true;
        }

        return false;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values.Order()];
        return sorted.Length == 0 ? ShortWithoutBeatsSeconds : sorted[sorted.Length / 2];
    }
}

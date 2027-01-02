// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;
using static TrayKey.Core.Song.SegmentFolding;

namespace TrayKey.Core.Song;

/// <summary>The chord path of a whole file (<see cref="ChordOffline.Decode"/>: a class for every frame) made into the stretches a chart is written
/// from.</summary>
public static class ChordSegments
{
    /// <summary>The shortest stretch that is a chord and not a flicker of the model (<see cref="ChordOptions.ShortestSeconds"/> says why this
    /// long).</summary>
    public const double ShortestSeconds = 0.3;

    /// <summary>The certainty under which a chord counts as unsure (<see cref="ChordSegment.Unsure"/>): the top of the highest tenth of
    /// certainty, among those holding at least 1 % of the scored time, in which the chord was right less than half the time. On 259 pieces
    /// that had not taught the network a chord of certainty 0.7 to 0.8 was right just under half of the time (998 s) and one of 0.8 to 0.9 61 %
    /// (2,584 s), rising to 91 % at 0.9 and over; 4.3 % of the time shown there lies under 0.8. A rule fixed before the run: change the level only
    /// with a new measurement, and with the network, since each is sure in its own way.</summary>
    public const double UnsureBelow = 0.8;

    /// <summary>The runs of one class in <paramref name="path"/>, as the class, the frame it starts at and the frames it holds; nothing
    /// folded.</summary>
    public static IReadOnlyList<(int Class, int Start, int Length)> Runs(IReadOnlyList<int> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var runs = new List<(int, int, int)>();
        for (int start = 0; start < path.Count;)
        {
            int end = start;
            while (end < path.Count && path[end] == path[start])
            {
                end++;
            }

            runs.Add((path[start], start, end - start));
            start = end;
        }

        return runs;
    }

    /// <summary>The segments of <paramref name="path"/>, whose frame <c>k</c> spans <c>k * hopSeconds</c> to <c>(k + 1) * hopSeconds</c>: one for
    /// each run of a class, a run shorter than <paramref name="shortestSeconds"/> given to the longer neighbour, and the last ending at
    /// <paramref name="durationSeconds"/>, where the song does and not where its last frame would. Every boundary between two segments is moved by
    /// <paramref name="boundaryShiftSeconds"/> and held between 0 and the duration; the song's own start and end do not move, and a segment the
    /// holding leaves with no length is dropped. With <paramref name="snapTo"/> (times in order) each of those boundaries then moves to the nearest
    /// one of them within <paramref name="snapWithin"/>; the boundaries stay in order, a segment left with no length is dropped and chords that
    /// end up side by side are one. With <paramref name="posteriors"/> (<see cref="ChordOffline.Posteriors"/>: 25 for each frame of the path)
    /// a segment's <see cref="ChordSegment.Confidence"/> is the mean, over the frames of its run, of the probability of the chord it ended up
    /// as: the frames a fold gave it count with that chord's probability, which is low where the model heard another; two stretches a snap
    /// joined are averaged over the frames of both, and a stretch that was dropped counts for nothing. With none every segment has 1.</summary>
    /// <exception cref="ArgumentException">The posteriors are not 25 for each frame of the path.</exception>
    public static IReadOnlyList<ChordSegment> FromPath(
        IReadOnlyList<int> path, double hopSeconds, double durationSeconds, double shortestSeconds = ShortestSeconds,
        double boundaryShiftSeconds = 0, IReadOnlyList<double>? snapTo = null, double snapWithin = 0, ReadOnlySpan<float> posteriors = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(hopSeconds, 0);
        ArgumentNullException.ThrowIfNull(path);
        bool measured = !posteriors.IsEmpty;
        if (measured && posteriors.Length != path.Count * ChordClasses.Count)
        {
            throw new ArgumentException(
                $"The posteriors are {ChordClasses.Count} for each frame: {posteriors.Length} values for {path.Count} frames.", nameof(posteriors));
        }

        // Folded in frames, which are whole numbers: a run of three frames is not "0.30000000000000004 s" against a flicker's 0.3.
        List<Piece<int>> pieces = [.. Runs(path).Select(run => new Piece<int>(run.Start, run.Start + run.Length, run.Class))];
        FoldShortest(pieces, Math.Ceiling((shortestSeconds / hopSeconds) - 1e-9));

        var segments = new List<ChordSegment>(pieces.Count);
        double start = 0;

        // The probability summed over the frames of the segment added last, and how many they are: a snap may add a second stretch to it.
        double probability = 0;
        int frames = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            double end = i == pieces.Count - 1
                ? durationSeconds
                : Math.Clamp((pieces[i].End * hopSeconds) + boundaryShiftSeconds, 0, durationSeconds);
            if (snapTo is not null && i < pieces.Count - 1)
            {
                // The nearest tatum never moves a boundary past the next one's (it is monotone), so order holds; equal ones are dropped below.
                end = Math.Clamp(ChordBeats.Snap(end, snapTo, snapWithin), 0, durationSeconds);
            }

            // Boundaries stay in order (one shift moves them all alike, and holding keeps them ordered), so the only segments left with
            // no length are the ones held at an end of the song, and no two equal chords are ever left side by side.
            if (end > start || pieces.Count == 1)
            {
                Chord? chord = ChordClasses.ToChord(pieces[i].Value);
                bool joins = segments.Count > 0 && segments[^1].Chord == chord;
                if (!joins)
                {
                    probability = 0;
                    frames = 0;
                }

                for (int frame = (int)pieces[i].Start; measured && frame < (int)pieces[i].End; frame++)
                {
                    probability += posteriors[(frame * ChordClasses.Count) + pieces[i].Value];
                    frames++;
                }

                // 25 floats that add up to 1 only to a float's rounding can average a hair over it.
                double confidence = frames > 0 ? Math.Min(1, probability / frames) : 1;
                if (joins)
                {
                    // A snap dropped what lay between two stretches of one chord.
                    segments[^1] = segments[^1] with { EndSeconds = end, Confidence = confidence };
                }
                else
                {
                    segments.Add(new ChordSegment(start, end, chord, confidence));
                }
            }

            start = end;
        }

        return segments;
    }
}

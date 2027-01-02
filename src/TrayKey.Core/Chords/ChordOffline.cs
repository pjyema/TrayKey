// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Chords;

/// <summary>
/// A chord model over a whole file: frames centred on every 2,205th sample with silence before the first and after the last, read in windows that
/// overlap, and a CRF's Viterbi over all of them. It needs the end of the song to decide the start, so it is for a whole file and not for the live
/// panel.
/// </summary>
public static class ChordOffline
{
    /// <summary>
    /// What the model says of every frame of <paramref name="samples"/>, of which there are <c>ceil(samples / hop)</c>. Each frame is taken from a
    /// window that has music on both sides of it, as far as the file has any. <paramref name="cancellationToken"/> is looked at before every
    /// window, so a cancelled song stops within one (under half a minute of music).
    /// </summary>
    public static ChordFrames Scores(IChordDetector detector, ReadOnlySpan<float> samples, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(detector);
        int hop = detector.HopSamples;
        int half = detector.FrameSamples / 2;
        int frames = (samples.Length + hop - 1) / hop;
        int window = Math.Min(detector.WindowFrames, frames);
        var chords = new float[frames * ChordClasses.Count];
        float[] keys = [];
        var audio = new float[(Math.Max(0, window - 1) * hop) + detector.FrameSamples];
        int done = 0;
        for (int start = 0; done < frames; start += window - (2 * detector.EdgeFrames))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The last window ends with the file and not past it: silence inside a window would change how loud the rest of it seems.
            bool last = start + window >= frames;
            int first = last ? frames - window : start;
            int from = (first * hop) - half;
            int skipped = Math.Max(0, -from);
            Array.Clear(audio);
            ReadOnlySpan<float> heard = samples[Math.Max(0, from)..];
            heard[..Math.Min(heard.Length, audio.Length - skipped)].CopyTo(audio.AsSpan(skipped));

            ChordFrames found = detector.Score(audio);
            if (found.Chords.Length != window * ChordClasses.Count || (found.Keys.Length != 0 && found.Keys.Length != window * MusicalKey.Count))
            {
                throw new InvalidOperationException(
                    $"The chord model gave {found.Chords.Length} chord and {found.Keys.Length} key scores for a window of {window} frames.");
            }

            int end = last ? frames : first + window - detector.EdgeFrames;
            Copy(found.Chords, chords, ChordClasses.Count);
            if (found.Keys.Length > 0)
            {
                keys = keys.Length == 0 ? new float[frames * MusicalKey.Count] : keys;
                Copy(found.Keys, keys, MusicalKey.Count);
            }

            done = end;

            void Copy(float[] scores, float[] whole, int classes) =>
                Array.Copy(scores, (done - first) * classes, whole, done * classes, (end - done) * classes);
        }

        return new ChordFrames(chords, keys);
    }

    /// <summary>
    /// The whole-file decoding of <paramref name="scores"/> (<c>frames * 25</c>): the Viterbi path through all the frames from the CRF's start
    /// potential, its final potential added
    /// at the last, traced back. One class for each frame.
    /// </summary>
    public static int[] Decode(ChordCrf crf, ReadOnlySpan<float> scores)
    {
        ArgumentNullException.ThrowIfNull(crf);
        const int Classes = ChordClasses.Count;
        if (scores.Length % Classes != 0)
        {
            throw new ArgumentException($"Scores are {Classes} for each frame: {scores.Length} values are not whole frames.", nameof(scores));
        }

        int frames = scores.Length / Classes;
        var path = new int[frames];
        if (frames == 0)
        {
            return path;
        }

        var pointers = new byte[frames * Classes];
        var best = new double[Classes];
        var next = new double[Classes];
        for (int y = 0; y < Classes; y++)
        {
            best[y] = crf.Start[y];
        }

        for (int t = 0; t < frames; t++)
        {
            for (int to = 0; to < Classes; to++)
            {
                double top = double.NegativeInfinity;
                int from = 0;
                for (int candidate = 0; candidate < Classes; candidate++)
                {
                    double value = best[candidate] + crf.Transition(candidate, to);
                    if (value > top)
                    {
                        top = value;
                        from = candidate;
                    }
                }

                pointers[(t * Classes) + to] = (byte)from;
                next[to] = scores[(t * Classes) + to] + top;
            }

            (best, next) = (next, best);
        }

        int state = 0;
        double largest = double.NegativeInfinity;
        for (int y = 0; y < Classes; y++)
        {
            double value = best[y] + crf.Final[y];
            if (value > largest)
            {
                largest = value;
                state = y;
            }
        }

        for (int t = frames - 1; t >= 0; t--)
        {
            path[t] = state;
            state = pointers[(t * Classes) + state];
        }

        return path;
    }

    /// <summary>
    /// How likely each class is at each frame of <paramref name="scores"/> (<c>frames * 25</c>), given the whole file: the CRF's forward-backward
    /// pass over the potentials <see cref="Decode"/> reads (the start stepping into the first frame, the transitions, the final at the last).
    /// <c>frames * 25</c> probabilities, the 25 of a frame adding up to 1. It says how sure the model was of the path, and changes none of it.
    /// </summary>
    public static float[] Posteriors(ChordCrf crf, ReadOnlySpan<float> scores)
    {
        ArgumentNullException.ThrowIfNull(crf);
        const int Classes = ChordClasses.Count;
        if (scores.Length % Classes != 0)
        {
            throw new ArgumentException($"Scores are {Classes} for each frame: {scores.Length} values are not whole frames.", nameof(scores));
        }

        int frames = scores.Length / Classes;
        var posteriors = new float[scores.Length];
        if (frames == 0)
        {
            return posteriors;
        }

        // Logarithms throughout, summed in double: the weight of a path through a whole song is far outside what a number can hold.
        Span<double> terms = stackalloc double[Classes];
        var forward = new double[frames * Classes];
        for (int t = 0; t < frames; t++)
        {
            ReadOnlySpan<double> before = t == 0 ? crf.Start : forward.AsSpan((t - 1) * Classes, Classes);
            for (int to = 0; to < Classes; to++)
            {
                for (int from = 0; from < Classes; from++)
                {
                    terms[from] = before[from] + crf.Transition(from, to);
                }

                forward[(t * Classes) + to] = scores[(t * Classes) + to] + LogSumExp(terms);
            }
        }

        Span<double> backward = stackalloc double[Classes];
        Span<double> earlier = stackalloc double[Classes];
        crf.Final.CopyTo(backward);
        for (int t = frames - 1; t >= 0; t--)
        {
            for (int y = 0; y < Classes; y++)
            {
                terms[y] = forward[(t * Classes) + y] + backward[y];
            }

            // Each frame is scaled by its own total, which is the same number at every frame but for rounding: so a frame's 25 add up to 1.
            double total = LogSumExp(terms);
            for (int y = 0; y < Classes; y++)
            {
                posteriors[(t * Classes) + y] = (float)Math.Exp(terms[y] - total);
            }

            if (t == 0)
            {
                break;
            }

            for (int from = 0; from < Classes; from++)
            {
                for (int to = 0; to < Classes; to++)
                {
                    terms[to] = crf.Transition(from, to) + scores[(t * Classes) + to] + backward[to];
                }

                earlier[from] = LogSumExp(terms);
            }

            earlier.CopyTo(backward);
        }

        return posteriors;
    }

    private static double LogSumExp(ReadOnlySpan<double> values)
    {
        double largest = double.NegativeInfinity;
        foreach (double value in values)
        {
            largest = Math.Max(largest, value);
        }

        if (double.IsNegativeInfinity(largest))
        {
            return largest;
        }

        double sum = 0;
        foreach (double value in values)
        {
            sum += Math.Exp(value - largest);
        }

        return largest + Math.Log(sum);
    }
}

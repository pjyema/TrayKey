// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2012-2014 Department of Computational Perception, Johannes Kepler University, Linz, Austria
// SPDX-FileCopyrightText: 2012-2014 Austrian Research Institute for Artificial Intelligence (OFAI), Vienna, Austria
// SPDX-License-Identifier: GPL-3.0-or-later AND BSD-2-Clause
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Numerics;

namespace TrayKey.TempoDetection;

/// <summary>madmom's online DBN beat tracker (<c>DBNBeatTrackingProcessor(online=True)</c>; Böck, Krebs and Widmer, ISMIR 2014, with Krebs, Böck
/// and Widmer's efficient state space, ISMIR 2015), a frame of beat activation at a time. The hidden state is a tempo (an interval of
/// whole frames) and a position in the beat; within a beat the position advances a state a frame, and where a beat ends the tempo may
/// change, by an exponential distribution that prefers none. A state in the first sixteenth of a beat sees the activation as the evidence
/// for a beat, any other as the evidence against. The forward algorithm gives the likeliest state each frame, and a beat is declared when
/// it is in the first sixteenth of a beat, not sooner after the last than the fastest tempo allows.</summary>
/// <remarks>
/// Held to madmom's on fixture activations (<c>beat-dbn.json</c>): the same beats. <see cref="SetRange"/> rebuilds the state space and
/// keeps the probability of the tempos the two ranges have in common. Not thread-safe: one owner feeds it the frames in order.
/// </remarks>
public sealed class BeatDbn
{
    /// <summary>Frames a second: madmom's beat networks'.</summary>
    public const int FramesPerSecond = 100;

    private const double TransitionLambda = 100.0;
    private const double ObservationLambda = 16.0;

    private double[] distribution = [];
    private double[] next = [];
    private int[] intervals = [];
    private int[] firstStates = [];
    private int[] lastStates = [];
    private bool[] inBeat = [];
    private int[] beatStates = [];      // how many states of each tempo are in the first sixteenth of the beat
    private (int From, double Probability)[][] entering = [];
    private double maxBpm;
    private long frame;
    private double lastBeat;
    private bool hasBeat;

    public BeatDbn(double minBpm = 55, double maxBpm = 215)
    {
        Build(minBpm, maxBpm);
        Reset();
    }

    /// <summary>The tempo of the last two beats it declared, BPM; 0 until there have been two.</summary>
    public double TempoBpm { get; private set; }

    /// <summary>Narrows (or widens) the tempos it follows, keeping what it believes about the ones that stay.</summary>
    public void SetRange(double lowBpm, double highBpm)
    {
        int[] oldIntervals = intervals;
        int[] oldFirst = firstStates;
        double[] old = distribution;
        Build(lowBpm, highBpm);
        double total = 0;
        for (int i = 0; i < intervals.Length; i++)
        {
            int at = Array.IndexOf(oldIntervals, intervals[i]);
            if (at < 0)
            {
                continue;
            }

            Array.Copy(old, oldFirst[at], distribution, firstStates[i], intervals[i]);
            for (int s = firstStates[i]; s <= lastStates[i]; s++)
            {
                total += distribution[s];
            }
        }

        if (total > 0)
        {
            for (int s = 0; s < distribution.Length; s++)
            {
                distribution[s] /= total;
            }
        }
        else
        {
            Array.Fill(distribution, 1.0 / distribution.Length);
        }
    }

    public void Reset()
    {
        Array.Fill(distribution, 1.0 / distribution.Length);
        frame = 0;
        lastBeat = 0;
        hasBeat = false;
        TempoBpm = 0;
    }

    /// <summary>Takes the next frame's beat activation (0 to 1, as the networks give it); whether this frame is a beat.</summary>
    public bool Step(float activation)
    {
        double beatDensity = activation;
        double otherDensity = (1.0 - activation) / (ObservationLambda - 1.0);

        // Within a beat the state moves on one place; at a beat's end the tempo may change, and the first state of each tempo takes what
        // arrives from the last states of all of them.
        for (int i = 0; i < intervals.Length; i++)
        {
            int first = firstStates[i];
            int last = lastStates[i];
            Array.Copy(distribution, first, next, first + 1, last - first);

            double arriving = 0;
            foreach ((int from, double probability) in entering[i])
            {
                arriving += distribution[lastStates[from]] * probability;
            }

            next[first] = arriving;
        }

        // What the activation says of each state: the first sixteenth of each beat sees it as a beat's, the rest of the beat as the
        // evidence against. In order, so the sum and the likeliest state are madmom's.
        double sum = 0;
        int best = 0;
        double bestValue = -1;
        for (int i = 0; i < intervals.Length; i++)
        {
            int first = firstStates[i];
            int beatEnd = first + beatStates[i];
            int end = lastStates[i] + 1;
            for (int s = first; s < end; s++)
            {
                double value = next[s] * (s < beatEnd ? beatDensity : otherDensity);
                next[s] = value;
                sum += value;
                if (value > bestValue)
                {
                    bestValue = value;
                    best = s;
                }
            }
        }

        bool ruledOut = !(sum > 0 && double.IsFinite(sum));
        if (!ruledOut)
        {
            Divide(next, sum);
        }
        else
        {
            // An activation that rules out every state: start from not knowing, as a restart does, and no state is the likeliest.
            Array.Fill(next, 1.0 / next.Length);
        }

        (distribution, next) = (next, distribution);

        double time = frame / (double)FramesPerSecond;
        frame++;
        if (ruledOut || !inBeat[best] || time < lastBeat + (60.0 / maxBpm))
        {
            return false;
        }

        // The forward path often reports several beats close together: only one more than the fastest tempo's interval after the last counts.
        TempoBpm = hasBeat ? 60.0 / (time - lastBeat) : 0;
        lastBeat = time;
        hasBeat = true;
        return true;
    }

    /// <summary>Divides each of <paramref name="values"/> by <paramref name="divisor"/>, a vector at a time: the same division a state at
    /// a time would do, to the last bit.</summary>
    private static void Divide(double[] values, double divisor)
    {
        int width = Vector<double>.Count;
        var by = new Vector<double>(divisor);
        int i = 0;
        for (; i <= values.Length - width; i += width)
        {
            (new Vector<double>(values, i) / by).CopyTo(values, i);
        }

        for (; i < values.Length; i++)
        {
            values[i] /= divisor;
        }
    }

    private void Build(double lowBpm, double highBpm)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lowBpm, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(highBpm, lowBpm);
        maxBpm = highBpm;

        // madmom's BeatStateSpace: the intervals from the fastest tempo's rounded up to the slowest's, in whole frames (numpy rounds half to even).
        int shortest = (int)Math.Round(60.0 * FramesPerSecond / highBpm, MidpointRounding.ToEven);
        int longest = (int)Math.Round(60.0 * FramesPerSecond / lowBpm, MidpointRounding.ToEven);
        ArgumentOutOfRangeException.ThrowIfLessThan(longest, shortest);
        intervals = [.. Enumerable.Range(shortest, longest - shortest + 1)];
        firstStates = new int[intervals.Length];
        lastStates = new int[intervals.Length];
        int count = 0;
        for (int i = 0; i < intervals.Length; i++)
        {
            firstStates[i] = count;
            count += intervals[i];
            lastStates[i] = count - 1;
        }

        // The states within a sixteenth of the beat's start see the activation as a beat's; the position is numpy's linspace(0, 1,
        // interval, endpoint=False).
        inBeat = new bool[count];
        beatStates = new int[intervals.Length];
        const double Border = 1.0 / ObservationLambda;
        for (int i = 0; i < intervals.Length; i++)
        {
            double step = 1.0 / intervals[i];
            for (int j = 0; j < intervals[i]; j++)
            {
                inBeat[firstStates[i] + j] = j * step < Border;
                beatStates[i] += inBeat[firstStates[i] + j] ? 1 : 0;      // the beat's states come first: position grows with j
            }
        }

        // The tempo change at a beat's end: exp(-lambda |interval ratio - 1|), the ones too improbable dropped, each tempo's way out normalised.
        const double Threshold = 2.220446049250313e-16;                    // numpy's spacing(1)
        var probability = new double[intervals.Length, intervals.Length];
        for (int from = 0; from < intervals.Length; from++)
        {
            double total = 0;
            for (int to = 0; to < intervals.Length; to++)
            {
                double p = Math.Exp(-TransitionLambda * Math.Abs((intervals[to] / (double)intervals[from]) - 1.0));
                probability[from, to] = p <= Threshold ? 0 : p;
                total += probability[from, to];
            }

            for (int to = 0; to < intervals.Length; to++)
            {
                probability[from, to] /= total;
            }
        }

        entering = new (int, double)[intervals.Length][];
        for (int to = 0; to < intervals.Length; to++)
        {
            var list = new List<(int, double)>();
            for (int from = 0; from < intervals.Length; from++)
            {
                if (probability[from, to] != 0)
                {
                    list.Add((from, probability[from, to]));
                }
            }

            entering[to] = [.. list];
        }

        distribution = new double[count];
        next = new double[count];
    }
}

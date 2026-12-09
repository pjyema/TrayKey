// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TestSupport;

/// <summary>
/// A beat follower that knows the answer: it finds beats on a grid it was told (a tempo and a phase, counted from the first sample it is
/// given since its last reset) and reports, for each hop of the samples it is given, an onset equal to the loudest sample in the hop times
/// ten, so a test can make a peak with a click. It counts what it is given and how often it is reset.
/// </summary>
internal sealed class FakeBeatFollower(int sampleRate, double bpm, double firstBeatSample = 0, double stability = 0.9) : IBeatFollower
{
    private long fed;

    public int SampleRate => sampleRate;

    public int OnsetHop => 256;

    public int OnsetWindow => 1024;

    /// <summary>How many samples it has been given since it was made (not cleared by a reset).</summary>
    public long TotalFed { get; private set; }

    /// <summary>The samples it was given in the first call, and in each call after it, in order.</summary>
    public List<int> CallSizes { get; } = [];

    public int Resets { get; private set; }

    public double? LowBpm { get; private set; }

    public double? HighBpm { get; private set; }

    public BeatPrediction Prediction
    {
        get
        {
            if (TotalFed == 0 || stability <= 0)
            {
                return BeatPrediction.None;
            }

            double period = 60.0 * sampleRate / bpm;
            long newest = fed;
            double behind = Math.Floor((newest - firstBeatSample) / period);
            double[] beats = [.. Enumerable.Range(-1, 5).Select(k => firstBeatSample + ((behind + k) * period))];
            return new BeatPrediction(beats, beats.Count(beat => beat <= newest), bpm, stability);
        }
    }

    public void Add(ReadOnlySpan<float> samples, Action<long, double> onset)
    {
        CallSizes.Add(samples.Length);
        TotalFed += samples.Length;
        long before = fed;
        fed += samples.Length;
        for (long frame = before / OnsetHop; frame < fed / OnsetHop; frame++)
        {
            // A hop completed: its loudest sample is in what was given if it ends inside this call; the fake keeps it simple and reads the
            // part of the hop in this call.
            long from = Math.Max(frame * OnsetHop, before) - before;
            long to = Math.Min((frame + 1) * OnsetHop, fed) - before;
            double loudest = 0;
            for (long i = from; i < to; i++)
            {
                loudest = Math.Max(loudest, Math.Abs(samples[(int)i]));
            }

            onset(frame, loudest * 10);
        }
    }

    public void SetRange(double? lowBpm, double? highBpm) => (LowBpm, HighBpm) = (lowBpm, highBpm);

    public void Reset()
    {
        Resets++;
        fed = 0;
    }
}

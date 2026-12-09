// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TestSupport;

/// <summary>A beat follower that knows the beats: 128 BPM from a quarter of a second in, and the next two it expects (the tray's real one
/// is madmom's tracker, which the Tests project holds to madmom's).</summary>
internal sealed class FakePulseFollower(int sampleRate, double bpm = 128, double firstBeatSample = 5512.5) : IBeatFollower
{
    private long fed;

    public int SampleRate => sampleRate;

    public int OnsetHop => 256;

    public int OnsetWindow => 1024;

    /// <summary>How many samples it has been given in all.</summary>
    public long TotalFed { get; private set; }

    public BeatPrediction Prediction
    {
        get
        {
            double period = 60.0 * sampleRate / bpm;
            double behind = Math.Floor((fed - 1 - firstBeatSample) / period);
            if (fed < firstBeatSample + (2 * period))
            {
                return BeatPrediction.None;
            }

            double[] beats = [.. Enumerable.Range(-1, 4).Select(k => firstBeatSample + ((behind + k) * period))];
            return new BeatPrediction(beats, 2, bpm, 0.95);
        }
    }

    public void Add(ReadOnlySpan<float> samples, Action<long, double> onset)
    {
        TotalFed += samples.Length;
        fed += samples.Length;
    }

    public void SetRange(double? lowBpm, double? highBpm)
    {
    }

    public void Reset() => fed = 0;
}

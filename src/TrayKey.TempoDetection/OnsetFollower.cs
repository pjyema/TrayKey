// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>The beat follower of a copy without the beat model: it finds no beats and gives the onsets of <see cref="LiveOnsets"/> to the peaks, so
/// the light still follows the energy and the loud hits. The app's own flux is not enough for a pulse (a real-time PLP on it is on the
/// beat a quarter of the time), so it does not try.</summary>
/// <remarks>Not thread-safe: one owner feeds it the samples as they come, in order.</remarks>
public sealed class OnsetFollower(int sampleRate = 22050) : IBeatFollower
{
    private readonly LiveOnsets onsets = new(sampleRate);

    public int SampleRate => sampleRate;

    public int OnsetHop => OnsetBands.HopSize;

    public int OnsetWindow => OnsetBands.FftSize;

    public BeatPrediction Prediction => BeatPrediction.None;

    public void Add(ReadOnlySpan<float> samples, Action<long, double> onset)
    {
        ArgumentNullException.ThrowIfNull(onset);
        onsets.Add(samples, frame => onset(frame.Index, frame.Onset));
    }

    public void SetRange(double? lowBpm, double? highBpm)
    {
        // There is no tempo to narrow.
    }

    public void Reset() => onsets.Reset();
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>
/// A live beat follower: given audio as it arrives, it says where the beats fall, the next ones in advance. It owns its front end and says each
/// onset it finds on the way, which the peaks that flash the light are picked from. Tests use a fake; the app's is the real-time pulse of
/// <c>TrayKey.TempoDetection</c>.
/// </summary>
/// <remarks>Not thread-safe: one owner feeds it the samples as they come, in order.</remarks>
public interface IBeatFollower
{
    int SampleRate { get; }

    /// <summary>Samples between onset frames (the app's flux: 256).</summary>
    int OnsetHop { get; }

    /// <summary>Samples in an onset frame (the app's flux: 1,024).</summary>
    int OnsetWindow { get; }

    BeatPrediction Prediction { get; }

    /// <summary>Gives it the next samples. <paramref name="onset"/> is called for each onset frame they complete, in order, with the frame's number
    /// since the last
    /// <see cref="Reset"/> and its onset (the flux over its recent mean).</summary>
    void Add(ReadOnlySpan<float> samples, Action<long, double> onset);

    /// <summary>Narrows the tempo it looks for to between two BPM (round the tempo shown), or, with <c>null</c>, its full range.</summary>
    void SetRange(double? lowBpm, double? highBpm);

    void Reset();
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>Scores a replay of two tracks played back to back.</summary>
public static class TransitionScoring
{
    /// <summary>Measures how quickly the display caught up with the second track, and how long it kept showing something else. Each reading's
    /// display is taken to hold until the next one, as in <see cref="ReplayStatistics"/>.</summary>
    public static TransitionScore Score(
        IReadOnlyList<TimedReading> readings, double durationSeconds, double boundarySeconds, MusicalKey newKey)
    {
        ArgumentNullException.ThrowIfNull(readings);

        double? secondsToNewKey = null;
        double? secondsToFirstShown = null;
        double wrongSeconds = 0;

        for (int i = 0; i < readings.Count; i++)
        {
            TimedReading current = readings[i];
            double until = i + 1 < readings.Count ? readings[i + 1].AtSeconds : durationSeconds;
            double from = Math.Max(current.AtSeconds, boundarySeconds);
            if (until <= from || current.Reading.State is not (ListeningState.Listening or ListeningState.Quiet)
                || current.Reading.Key is not { } estimate)
            {
                continue;
            }

            if (estimate.Key == newKey)
            {
                secondsToFirstShown ??= from - boundarySeconds;
            }

            if (!estimate.IsSettled)
            {
                continue;
            }

            if (estimate.Key == newKey)
            {
                secondsToNewKey ??= from - boundarySeconds;
            }
            else
            {
                wrongSeconds += until - from;
            }
        }

        return new TransitionScore(boundarySeconds, secondsToNewKey, wrongSeconds, secondsToFirstShown);
    }
}

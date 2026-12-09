// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Reports;

/// <summary>Console rendering of readings, shared by live and file modes so they look the same.</summary>
internal static class ReadingFormatter
{
    /// <summary>One line per analysis: what a user would see (smoothed key and tempo), then the raw readings it came from; showing both is
    /// how smoothing gets judged. A trailing "?" marks an estimate that has not settled yet.</summary>
    public static string Describe(ListeningReading reading)
    {
        string key = reading.Key is { } k
            ? Invariant.Format($"{k.Key.Name + (k.IsSettled ? "" : "?"),-10} {k.Key.Camelot,-3} {k.Confidence,4:P0} ") +
                Invariant.Format($"({k.Key.CamelotNumber}A/B {k.CamelotConfidence,4:P0})")
            : Invariant.Format($"{"-",-10} {"",-3} {"",4} {"",12}");

        string tempo = reading.Tempo is { } t
            ? Invariant.Format($"{t.Bpm,6:F1} BPM{(t.IsSettled ? " " : "?")} {t.Confidence,4:P0}")
            : Invariant.Format($"{"-",6} BPM  {"",4}");

        string rawKey = reading.KeyRaw is { } kr
            ? string.Join(", ", kr.Top(3).Select(e => Invariant.Format($"{e.Key.Name} {e.Score:P0}")))
            : "-";

        string rawTempo = reading.TempoRaw switch
        {
            { HasPulse: true } tr => string.Join(" / ", tr.Peaks(2).Select(p => Invariant.Format($"{p.Bpm:F1}")))
                + Invariant.Format($" (pulse {tr.PulseClarity:F2})"),
            { } tr => Invariant.Format($"no pulse (onsets {tr.OnsetStrength:F2}, periodicity {tr.PulseClarity:F2})"),
            null => "-",
        };

        return Invariant.Format($"{key}  {tempo}   raw: {rawKey,-40} | {rawTempo,-26} [{reading.LevelDb,6:F1} dBFS, ") +
            Invariant.Format($"{reading.KeyTime.TotalMilliseconds,3:F0}+{reading.TempoTime.TotalMilliseconds:F0} ms]");
    }

    /// <summary>Human summary of what the display showed over a replay.</summary>
    public static IEnumerable<string> Summarise(ReplayStatistics statistics)
    {
        if (statistics.SettledSeconds <= 0)
        {
            yield return "Key never settled.";
        }
        else
        {
            yield return Invariant.Format($"Key settled after {statistics.FirstSettledAtSeconds:F1} s. Time on display once settled:");
            foreach (var (key, seconds) in statistics.DisplayedKeys)
            {
                yield return Invariant.Format(
                    $"  {key.Name,-9} {key.Camelot,-3} {seconds / statistics.SettledSeconds,5:P0}  ({seconds:F0} s)");
            }
        }

        yield return statistics.TypicalBpm is { } bpm
            ? Invariant.Format($"Tempo: {bpm:F1} BPM (time-weighted median of the settled display).")
            : "Tempo never settled.";
    }
}

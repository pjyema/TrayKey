// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// Real S-KEY readings from live listening sessions, transcribed from the CLI's raw output.
/// </summary>
/// <remarks>
/// <para>
/// These are what the smoothing layer was designed against, so they are kept as regression data:
/// if a change to <see cref="KeyTracker"/> makes these sessions display worse, the change is wrong
/// however good it looks on synthetic input.
/// </para>
/// <para>
/// The CLI only printed each reading's top three keys. The remaining probability is spread evenly
/// over the other 21, which is a fair approximation: the tails were visibly small.
/// </para>
/// </remarks>
internal static class ListeningLogFixtures
{
    /// <summary>One raw reading: when it was taken, how much audio it saw, and its top three.</summary>
    internal sealed record Reading(double AtSeconds, double WindowSeconds, KeyScores Scores);

    /// <summary>
    /// "Track 29" (G major), first stretch: a 5 s cold start, so the first two
    /// readings came from partial windows - and both said G minor.
    /// </summary>
    public static IReadOnlyList<Reading> ColdStartOpening() => Build(
        startWindowSeconds: 6.8,
        ("G minor", 30.6, "G major", 10, "D major", 7),
        ("G minor", 33.5, "G major", 15, "D minor", 11),
        ("G major", 67.2, "D major", 10, "D minor", 3),
        ("G major", 73.2, "D major", 15, "A major", 1),
        ("G major", 91.7, "D major", 1, "A minor", 1),
        ("G major", 95.6, "A minor", 0, "E minor", 0),
        ("G major", 75.6, "E minor", 10, "C major", 1));

    /// <summary>
    /// The same song after a seek to a verse, which sits on E minor - the relative minor - so two
    /// readings in a row pointed there.
    /// </summary>
    public static IReadOnlyList<Reading> ColdStartVerse() => Build(
        startWindowSeconds: 15,
        ("G major", 62.5, "E minor", 21, "C major", 2),
        ("E minor", 78.9, "B minor", 4, "G major", 1),
        ("E minor", 49.1, "G major", 34, "D major", 2),
        ("G major", 85.3, "E minor", 1, "B minor", 1),
        ("G major", 92.1, "A major", 0, "A minor", 0),
        ("G major", 89.7, "C major", 1, "A minor", 1),
        ("G major", 93.7, "C major", 1, "A minor", 1),
        ("G major", 43.8, "E minor", 16, "C major", 11));

    /// <summary>Index of the first bridge reading in <see cref="ModulatingSong"/>.</summary>
    public const int ModulatingBridgeStart = 17;

    /// <summary>Index of the first reading after the bridge in <see cref="ModulatingSong"/>.</summary>
    public const int ModulatingBridgeEnd = 21;

    /// <summary>
    /// "Track 30" (G#/Ab major), which spends much of its time on F minor (vi),
    /// C# major (IV) and Bb minor (ii), and modulates in the bridge - where the model reads B major.
    /// </summary>
    public static IReadOnlyList<Reading> ModulatingSong() => Build(
        startWindowSeconds: 5,
        ("F minor", 77.5, "D# major", 4, "Bb minor", 2),
        ("F minor", 51.2, "Bb minor", 14, "D# major", 6),
        ("F minor", 25.3, "G# major", 15, "Bb minor", 15),
        ("G# major", 63.7, "Bb minor", 11, "G# minor", 4),
        ("G# major", 78.1, "Bb minor", 6, "G# minor", 1),
        ("G# major", 53.3, "F minor", 11, "Bb minor", 10),
        ("G# major", 45.3, "Bb minor", 26, "F minor", 7),
        ("F minor", 31.3, "G# major", 23, "Bb minor", 16),
        ("G# major", 62.8, "Bb minor", 14, "C# major", 3),
        ("C# major", 31.3, "G# major", 23, "Bb minor", 10),
        ("C# major", 40.2, "G# major", 16, "D# minor", 9),
        ("D# minor", 33.8, "C# major", 21, "D# major", 7),
        ("D# minor", 22.1, "Bb minor", 19, "G# major", 13),
        ("Bb minor", 39.0, "G# major", 24, "D# minor", 6),
        ("G# major", 42.2, "Bb minor", 31, "G# minor", 3),
        ("G# major", 24.1, "Bb minor", 24, "F minor", 12),
        ("G# minor", 21.2, "B major", 13, "C# minor", 11),
        ("B major", 51.0, "C# minor", 11, "F# major", 8),       // bridge
        ("B major", 61.6, "F# major", 7, "C# minor", 4),
        ("B major", 40.5, "F# major", 14, "C# minor", 8),
        ("B major", 16.2, "C# major", 12, "F# major", 11),
        ("C# major", 34.3, "G# major", 34, "Bb minor", 4),      // back home
        ("G# major", 51.2, "C# major", 17, "Bb minor", 6));

    /// <summary>
    /// Readings were 5 s apart; the window grew from <paramref name="startWindowSeconds"/> in 5 s
    /// steps until it reached the 15 s buffer length.
    /// </summary>
    private static List<Reading> Build(
        double startWindowSeconds,
        params (string K1, double P1, string K2, double P2, string K3, double P3)[] rows)
    {
        var readings = new List<Reading>(rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            var (k1, p1, k2, p2, k3, p3) = rows[i];
            readings.Add(new Reading(
                AtSeconds: 5.0 * (i + 1),
                WindowSeconds: Math.Min(15.0, startWindowSeconds + (5.0 * i)),
                Scores: Distribution((k1, p1), (k2, p2), (k3, p3))));
        }

        return readings;
    }

    /// <summary>A 24-key distribution from its top entries (in percent), tail spread evenly.</summary>
    public static KeyScores Distribution(params (string Key, double Percent)[] top)
    {
        var scores = new float[MusicalKey.Count];
        double assigned = 0;
        foreach (var (key, percent) in top)
        {
            scores[KeyNotation.Parse(key).Index] = (float)(percent / 100.0);
            assigned += percent / 100.0;
        }

        float tail = (float)(Math.Max(0, 1.0 - assigned) / (MusicalKey.Count - top.Length));
        for (int i = 0; i < scores.Length; i++)
        {
            if (scores[i] == 0f)
            {
                scores[i] = tail;
            }
        }

        return new KeyScores(scores);
    }
}

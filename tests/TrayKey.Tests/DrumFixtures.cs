// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// Synthesised drum patterns at exact tempos: the tempo equivalent of <see cref="ToneFixtures"/>.
/// Deterministic (seeded noise), licence-free, and with ground truth to a fraction of a BPM.
/// </summary>
internal static class DrumFixtures
{
    public enum Drum
    {
        Kick,
        Snare,
        HiHat,
        Click,
    }

    /// <summary>A one-bar (four-beat) pattern: which drum sounds at which beat position.</summary>
    public sealed record Pattern(string Name, (double Beat, Drum Drum)[] Hits);

    /// <summary>House / techno: kick on every beat, clap on 2 and 4, open hat on the off-beats.</summary>
    public static readonly Pattern FourOnTheFloor = new("four-on-the-floor",
    [
        (0, Drum.Kick), (1, Drum.Kick), (2, Drum.Kick), (3, Drum.Kick),
        (1, Drum.Snare), (3, Drum.Snare),
        (0.5, Drum.HiHat), (1.5, Drum.HiHat), (2.5, Drum.HiHat), (3.5, Drum.HiHat),
    ]);

    /// <summary>Hip-hop: syncopated kick, snare on 2 and 4, straight eighth-note hats.</summary>
    public static readonly Pattern BoomBap = new("boom-bap",
    [
        (0, Drum.Kick), (1.75, Drum.Kick), (2.5, Drum.Kick),
        (1, Drum.Snare), (3, Drum.Snare),
        .. Enumerable.Range(0, 8).Select(i => (i * 0.5, Drum.HiHat)),
    ]);

    /// <summary>Drum and bass two-step: kick on 1 and the "and" of 3, snare on 2 and 4.</summary>
    public static readonly Pattern TwoStep = new("two-step",
    [
        (0, Drum.Kick), (2.5, Drum.Kick),
        (1, Drum.Snare), (3, Drum.Snare),
        .. Enumerable.Range(0, 8).Select(i => (i * 0.5, Drum.HiHat)),
    ]);

    /// <summary>A metronome: one click per beat, accent on the downbeat.</summary>
    public static readonly Pattern Metronome = new("metronome",
    [
        (0, Drum.Click), (1, Drum.Click), (2, Drum.Click), (3, Drum.Click),
    ]);

    /// <summary>Renders <paramref name="pattern"/> at <paramref name="bpm"/> for <paramref name="seconds"/>.</summary>
    public static float[] Render(Pattern pattern, double bpm, int sampleRate, double seconds, int seed = 7)
    {
        var output = new float[(int)(seconds * sampleRate)];
        var random = new Random(seed);
        double beatSeconds = 60.0 / bpm;
        double barSeconds = 4 * beatSeconds;

        for (double barStart = 0; barStart < seconds; barStart += barSeconds)
        {
            foreach ((double beat, Drum drum) in pattern.Hits)
            {
                int start = (int)Math.Round((barStart + (beat * beatSeconds)) * sampleRate);
                AddHit(output, start, drum, sampleRate, random, accent: beat == 0);
            }
        }

        return output;
    }

    /// <summary>Mixes several equal-length (or shorter) signals.</summary>
    public static float[] Mix(params (float[] Signal, float Gain)[] parts)
    {
        var output = new float[parts.Max(p => p.Signal.Length)];
        foreach ((float[] signal, float gain) in parts)
        {
            for (int i = 0; i < signal.Length; i++)
            {
                output[i] += signal[i] * gain;
            }
        }

        return output;
    }

    private static void AddHit(float[] output, int start, Drum drum, int rate, Random random, bool accent)
    {
        (double decaySeconds, double lengthSeconds, float gain) = drum switch
        {
            Drum.Kick => (0.12, 0.35, 0.9f),
            Drum.Snare => (0.10, 0.25, 0.45f),
            Drum.HiHat => (0.025, 0.08, 0.18f),
            _ => (0.015, 0.05, accent ? 0.8f : 0.5f),
        };

        int length = (int)(lengthSeconds * rate);
        double phase = 0;
        float previousNoise = 0f;
        for (int i = 0; i < length && start + i < output.Length; i++)
        {
            if (start + i < 0)
            {
                continue;
            }

            double t = (double)i / rate;
            double envelope = Math.Min(1.0, t / 0.001) * Math.Exp(-t / decaySeconds);
            float noise = (float)((random.NextDouble() * 2) - 1);

            double sample = drum switch
            {
                // A sine that falls from 110 Hz to 45 Hz: the classic synthesised kick.
                Drum.Kick => Math.Sin(phase += 2 * Math.PI * (45 + (65 * Math.Exp(-t / 0.03))) / rate),
                Drum.Snare => (0.6 * noise) + (0.4 * Math.Sin(2 * Math.PI * 185 * t)),
                // Differenced noise: crude high-pass, which is what makes a hat sound like a hat.
                Drum.HiHat => noise - previousNoise,
                _ => Math.Sin(2 * Math.PI * (accent ? 1500 : 1000) * t),
            };

            previousNoise = noise;
            output[start + i] += (float)(sample * envelope * gain);
        }
    }
}

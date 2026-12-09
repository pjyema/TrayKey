// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Wave;

namespace TrayKey.Tests;

/// <summary>
/// Synthesises test audio with a known key.
/// </summary>
/// <remarks>
/// Fixtures are generated rather than committed: nothing binary enters git, there are no dataset
/// licensing questions, the ground truth is exact by construction, and the tests stay deterministic.
/// </remarks>
internal static class ToneFixtures
{
    /// <summary>C major: I - IV - V - I, with the tonic at both ends.</summary>
    public static readonly (int Bass, int[] Chord)[] CMajorProgression =
    [
        (36, [60, 64, 67]),  // C
        (41, [65, 69, 72]),  // F
        (43, [67, 71, 74]),  // G
        (36, [60, 64, 67]),  // C
    ];

    /// <summary>
    /// A minor: i - iv - V - i. The E major chord supplies G#, the harmonic-minor leading tone,
    /// which is the clearest cue separating A minor from its relative C major - the exact
    /// distinction S-KEY exists to make.
    /// </summary>
    public static readonly (int Bass, int[] Chord)[] AMinorProgression =
    [
        (33, [57, 60, 64]),  // Am
        (38, [62, 65, 69]),  // Dm
        (40, [64, 68, 71]),  // E (major)
        (33, [57, 60, 64]),  // Am
    ];

    public static float Frequency(int midiNote) => (float)(440.0 * Math.Pow(2.0, (midiNote - 69) / 12.0));

    /// <summary>A frequency <paramref name="cents"/> hundredths of a semitone away from A440-tuned pitch.</summary>
    public static float Frequency(int midiNote, double cents) =>
        (float)(Frequency(midiNote) * Math.Pow(2.0, cents / 1200.0));

    /// <summary>The same progression shifted by a number of semitones, e.g. C major -&gt; D major.</summary>
    public static (int Bass, int[] Chord)[] Transpose((int Bass, int[] Chord)[] progression, int semitones) =>
        [.. progression.Select(chord => (chord.Bass + semitones, chord.Chord.Select(note => note + semitones).ToArray()))];

    /// <summary>Renders a chord progression as mono samples.</summary>
    public static float[] RenderProgression(
        (int Bass, int[] Chord)[] progression,
        int sampleRate,
        double secondsPerChord = 1.0,
        int repeats = 6,
        double detuneCents = 0.0)
    {
        int samplesPerChord = (int)(sampleRate * secondsPerChord);
        var output = new float[samplesPerChord * progression.Length * repeats];
        int position = 0;

        for (int repeat = 0; repeat < repeats; repeat++)
        {
            foreach ((int bass, int[] chord) in progression)
            {
                for (int i = 0; i < samplesPerChord; i++)
                {
                    double t = (double)i / sampleRate;

                    // Fast attack then decay, so the fixture also carries usable onsets for the
                    // tempo work in M2 rather than being a continuous drone.
                    double envelope = Math.Min(1.0, t / 0.01) * Math.Exp(-1.8 * t);

                    double value = 0.5 * (
                        Math.Sin(2 * Math.PI * Frequency(bass, detuneCents) * t) +
                        (0.35 * Math.Sin(2 * Math.PI * Frequency(bass, detuneCents) * 2 * t)));

                    foreach (int note in chord)
                    {
                        float f = Frequency(note, detuneCents);
                        for (int harmonic = 1; harmonic <= 4; harmonic++)
                        {
                            if (f * harmonic >= sampleRate / 2.0)
                            {
                                break;
                            }

                            double amplitude = harmonic switch { 1 => 1.0, 2 => 0.4, 3 => 0.22, _ => 0.12 };
                            value += amplitude * Math.Sin(2 * Math.PI * f * harmonic * t);
                        }
                    }

                    output[position++] = (float)(envelope * value * 0.055);
                }
            }
        }

        return output;
    }

    /// <summary>A constant-amplitude sine, for checking signal handling rather than musical content.</summary>
    public static float[] Sine(float frequency, int sampleRate, double seconds, float amplitude = 0.5f)
    {
        var samples = new float[(int)(sampleRate * seconds)];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = amplitude * (float)Math.Sin(2 * Math.PI * frequency * i / sampleRate);
        }

        return samples;
    }

    /// <summary>
    /// Packs mono samples into interleaved bytes in the requested device format, so the capture
    /// path can be exercised with every mix format a real machine might present.
    /// </summary>
    public static byte[] ToInterleavedBytes(ReadOnlySpan<float> mono, WaveFormat format)
    {
        int bytesPerSample = format.BitsPerSample / 8;
        var bytes = new byte[mono.Length * format.Channels * bytesPerSample];
        int offset = 0;

        foreach (float sample in mono)
        {
            for (int channel = 0; channel < format.Channels; channel++)
            {
                WriteSample(sample, format, bytes.AsSpan(offset, bytesPerSample));
                offset += bytesPerSample;
            }
        }

        return bytes;
    }

    private static void WriteSample(float sample, WaveFormat format, Span<byte> destination)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat)
        {
            BitConverter.TryWriteBytes(destination, sample);
            return;
        }

        switch (format.BitsPerSample)
        {
            case 16:
                BitConverter.TryWriteBytes(destination, (short)Math.Round(sample * 32767f));
                break;

            case 24:
                int value24 = (int)Math.Round(sample * 8388607f);
                destination[0] = (byte)value24;
                destination[1] = (byte)(value24 >> 8);
                destination[2] = (byte)(value24 >> 16);
                break;

            default:
                BitConverter.TryWriteBytes(destination, (int)Math.Round((double)sample * 2147483647.0));
                break;
        }
    }

    /// <summary>Convenience: the RMS level of a fixture, for sanity assertions.</summary>
    public static float Rms(ReadOnlySpan<float> samples) => SignalLevel.Rms(samples);
}

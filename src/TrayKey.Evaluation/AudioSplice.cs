// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>Joins two pieces of audio the way a player or a DJ moves from one track to the next.</summary>
public static class AudioSplice
{
    /// <summary>
    /// Plays <paramref name="first"/> then <paramref name="second"/> with no silence between them. An equal-power crossfade of
    /// <paramref name="crossfadeSamples"/> (zero is a hard cut, clamped to the shorter piece) keeps the mix as loud as either track alone;
    /// <paramref name="boundarySample"/> is where the change happens in the result.
    /// </summary>
    public static float[] Join(ReadOnlySpan<float> first, ReadOnlySpan<float> second, int crossfadeSamples, out int boundarySample)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(crossfadeSamples);

        int overlap = Math.Min(crossfadeSamples, Math.Min(first.Length, second.Length));
        var result = new float[first.Length + second.Length - overlap];

        int solo = first.Length - overlap;
        first[..solo].CopyTo(result);

        for (int i = 0; i < overlap; i++)
        {
            double angle = (i + 0.5) / overlap * (Math.PI / 2);
            result[solo + i] = (float)((first[solo + i] * Math.Cos(angle)) + (second[i] * Math.Sin(angle)));
        }

        second[overlap..].CopyTo(result.AsSpan(solo + overlap));

        boundarySample = solo + (overlap / 2);
        return result;
    }

    /// <summary>
    /// Plays <paramref name="first"/>, then <paramref name="gapSamples"/> of digital silence, then <paramref name="second"/>: a player
    /// that pauses between songs. Each track's edge next to the silence fades over <paramref name="fadeSamples"/> (shorter for a track
    /// shorter than two fades), so the cut is no click: a click is not silent and would look like sound to <see cref="ListeningBuffer"/>.
    /// <paramref name="boundarySample"/> is where the second track starts.
    /// </summary>
    public static float[] JoinWithGap(
        ReadOnlySpan<float> first, ReadOnlySpan<float> second, int gapSamples, int fadeSamples, out int boundarySample)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gapSamples);
        ArgumentOutOfRangeException.ThrowIfNegative(fadeSamples);

        var result = new float[first.Length + gapSamples + second.Length];
        first.CopyTo(result);
        second.CopyTo(result.AsSpan(first.Length + gapSamples));

        FadeOut(result.AsSpan(0, first.Length), fadeSamples);
        FadeIn(result.AsSpan(first.Length + gapSamples), fadeSamples);

        boundarySample = first.Length + gapSamples;
        return result;
    }

    /// <summary>
    /// Inserts digital silence into a piece of audio: after every <paramref name="soundSeconds"/> of it, <paramref name="silenceSeconds"/>
    /// of nothing, with fades of
    /// <paramref name="fadeSeconds"/> at each edge so there is no click. It inserts rather than replaces, so every note is still there and
    /// the gapped score's distance from the whole one's is the cost of the silence. There is no silence after the last piece.
    /// </summary>
    public static float[] InsertSilences(
        ReadOnlySpan<float> samples, int sampleRate, double soundSeconds, double silenceSeconds, double fadeSeconds = 0.02)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(soundSeconds, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(silenceSeconds, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(fadeSeconds);

        int sound = Math.Max(1, (int)Math.Round(soundSeconds * sampleRate));
        int silence = (int)Math.Round(silenceSeconds * sampleRate);
        int fade = (int)Math.Round(fadeSeconds * sampleRate);

        int pieces = (samples.Length + sound - 1) / sound;
        var result = new float[samples.Length + (Math.Max(0, pieces - 1) * silence)];

        int written = 0;
        for (int piece = 0; piece < pieces; piece++)
        {
            ReadOnlySpan<float> chunk = samples.Slice(piece * sound, Math.Min(sound, samples.Length - (piece * sound)));
            Span<float> target = result.AsSpan(written, chunk.Length);
            chunk.CopyTo(target);

            if (piece > 0)
            {
                FadeIn(target, fade);
            }

            if (piece < pieces - 1)
            {
                FadeOut(target, fade);
                written += silence;      // the result is zero-filled: skipping over it leaves the silence
            }

            written += chunk.Length;
        }

        return result;
    }

    private static void FadeIn(Span<float> piece, int fadeSamples)
    {
        int length = Math.Min(fadeSamples, piece.Length / 2);
        for (int i = 0; i < length; i++)
        {
            piece[i] *= (float)i / length;
        }
    }

    private static void FadeOut(Span<float> piece, int fadeSamples)
    {
        int length = Math.Min(fadeSamples, piece.Length / 2);
        for (int i = 0; i < length; i++)
        {
            piece[^(i + 1)] *= (float)i / length;
        }
    }
}

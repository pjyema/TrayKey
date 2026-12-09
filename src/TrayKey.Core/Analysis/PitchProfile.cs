// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>
/// How much of each of the twelve notes a stretch of audio contains, whatever octave it was played in: C is 0, C♯ is 1, up to B at 11. Scaled so the
/// strongest is 1, since the panel draws bars and absolute loudness is not its business. It is what was <i>heard</i>, not what a key
/// implies: the notes view lets a person check the key against the notes themselves.
/// </summary>
public sealed class PitchProfile
{
    public const int Count = 12;

    private readonly float[] strengths;

    private PitchProfile(float[] strengths) => this.strengths = strengths;

    /// <summary>The strength of one note, 0-1, by pitch class (C = 0).</summary>
    public float this[int pitchClass] => strengths[pitchClass];

    public ReadOnlySpan<float> AsSpan() => strengths;

    /// <summary>The pitch class heard most, which is 1 by construction.</summary>
    public int Strongest
    {
        get
        {
            int best = 0;
            for (int i = 1; i < strengths.Length; i++)
            {
                if (strengths[i] > strengths[best])
                {
                    best = i;
                }
            }

            return best;
        }
    }

    /// <summary>Builds a profile from how much energy each pitch class had, in any unit; false when there is none to speak of (silence, or a value
    /// that is not a finite, non-negative number).</summary>
    public static bool TryCreate(ReadOnlySpan<double> energies, out PitchProfile? profile)
    {
        profile = null;
        if (energies.Length != Count)
        {
            return false;
        }

        double maximum = 0;
        foreach (double energy in energies)
        {
            if (!double.IsFinite(energy) || energy < 0)
            {
                return false;
            }

            maximum = Math.Max(maximum, energy);
        }

        if (maximum <= 0)
        {
            return false;
        }

        var strengths = new float[Count];
        for (int i = 0; i < Count; i++)
        {
            strengths[i] = (float)(energies[i] / maximum);
        }

        profile = new PitchProfile(strengths);
        return true;
    }
}

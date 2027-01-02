// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Music;

namespace TrayKey.Core.Song;

/// <summary>Where, in time, a song changes from one key to another, worked out from the readings around the change.</summary>
/// <remarks>A reading is stamped with the end of the window it read, and a window that ends at <c>t</c> and is <c>w</c> long holds a share
/// <c>(t - c) / w</c> of new music if the key changed at <c>c</c>; its raw probabilities are about that mix of the two keys', so <c>c</c> is the time
/// that makes the readings around the change likeliest under that model. Each key counts together with its relative, since a window that holds both
/// reads as the relative of one of them (F♯ major then A major reads F♯ minor in between); when the two are each other's relatives that would say
/// nothing, so each then counts alone. What the chord network heard, where it was asked, is of one moment and not of a window: its frames before
/// <c>c</c> should say the old key and those after it the new one.</remarks>
internal static class KeyBoundaryFit
{
    /// <summary>How far either side of where the path changes the change may be put: a window's length.</summary>
    private const double SearchSeconds = 15;

    private const double StepSeconds = 0.5;

    /// <summary>Readings and frames further than this from the change say nothing about it.</summary>
    private const double NearSeconds = 40;

    /// <summary>The least a mix may give a reading, so one that rules both keys out does not decide the fit.</summary>
    private const double LeastLikelihood = 1e-3;

    /// <summary>The sound one reading answers for, in seconds: a frame counts for its part of it.</summary>
    private const double ReadingSeconds = 5;

    /// <summary>The time of the change from <paramref name="from"/> to <paramref name="to"/> that the evidence near <paramref name="about"/> makes
    /// likeliest, no earlier than <paramref name="earliest"/> and no later than <paramref name="latest"/>; the earliest of equally likely
    /// ones.</summary>
    public static double Place(
        IReadOnlyList<TimedReading> evidence, KeyFrames? network, MusicalKey from, MusicalKey to, double about, double earliest, double latest)
    {
        List<TimedReading> near = [.. evidence.Where(timed => Math.Abs(timed.AtSeconds - about) <= NearSeconds && timed.Reading.KeyRaw is not null)];
        double[]? heard = network is null ? null : Gains(network, from, to, about);

        double lowest = Math.Max(earliest, about - SearchSeconds);
        double highest = Math.Max(lowest, Math.Min(latest, about + SearchSeconds));
        double best = double.NegativeInfinity;
        double bestAt = lowest;
        for (double at = lowest; at <= highest + 1e-9; at += StepSeconds)
        {
            double sum = near.Sum(timed => LogLikelihood(timed, from, to, at));
            if (heard is not null)
            {
                sum += heard[Math.Clamp((int)Math.Ceiling(at / network!.HopSeconds), 0, heard.Length - 1)];
            }

            if (sum > best + 1e-9)
            {
                best = sum;
                bestAt = at;
            }
        }

        return bestAt;
    }

    private static double LogLikelihood(TimedReading timed, MusicalKey from, MusicalKey to, double at)
    {
        ReadOnlySpan<float> p = timed.Reading.KeyRaw!.AsSpan();
        bool relatives = from.Relative == to;
        double window = Math.Max(1, Math.Min(timed.Reading.WindowSeconds, timed.AtSeconds));
        double fromShare = p[from.Index] + (relatives ? 0 : p[from.Relative.Index]);
        double toShare = p[to.Index] + (relatives ? 0 : p[to.Relative.Index]);
        double newMusic = Math.Clamp((timed.AtSeconds - at) / window, 0, 1);
        return Math.Log(Math.Max(((1 - newMusic) * fromShare) + (newMusic * toShare), LeastLikelihood));
    }

    /// <summary>For each frame <c>k</c>, how much better the network's frames near the change are explained by the old key before <c>k</c> and the
    /// new one from it on than by the new key throughout.</summary>
    private static double[] Gains(KeyFrames network, MusicalKey from, MusicalKey to, double about)
    {
        double weight = network.HopSeconds / ReadingSeconds;
        double least = Math.Log(LeastLikelihood);
        var gains = new double[network.Count + 1];
        for (int frame = 0; frame < network.Count; frame++)
        {
            ReadOnlySpan<float> keys = network.LogProbabilities.AsSpan(frame * MusicalKey.Count, MusicalKey.Count);
            bool near = Math.Abs((frame * network.HopSeconds) - about) <= NearSeconds;
            gains[frame + 1] = gains[frame] + (near ? weight * (Math.Max(keys[from.Index], least) - Math.Max(keys[to.Index], least)) : 0);
        }

        return gains;
    }
}

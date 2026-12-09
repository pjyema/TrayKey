// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// The beat networks' front end at 22,050 Hz: madmom's online beat features (frames of 2,048 samples at 44,100 Hz every 441, the window
/// ending at the frame's time, its logarithmic filterbank, <c>log10(1 + x)</c>, the rise since the frame before) as the same frames of
/// 1,024 samples every 220.5. The fixture's features are the ones <c>tools/models/export-madmom-beats.py</c> computes for a test signal,
/// which it holds to madmom's own on that signal resampled up.
/// </summary>
public class BeatFrontEndTests
{
    private const int Rate = 22050;

    private static readonly Lazy<JsonElement> Fixture = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "beat-frontend.json"))).RootElement);

    /// <summary>The exporter's <c>test_audio</c>: clicks every <paramref name="period"/> seconds over a drone, faded in and out over 50 ms.</summary>
    internal static float[] TestSignal(double seconds, double period)
    {
        int count = (int)(Rate * seconds);
        var signal = new float[count];
        double last = (count - 1) / (double)Rate;
        for (int n = 0; n < count; n++)
        {
            double t = n / (double)Rate;
            double value = (0.15 * Math.Sin(2 * Math.PI * 110 * t)) + (0.05 * Math.Sin((2 * Math.PI * 220.5 * t) + 1.0));
            for (double beat = period / 2; beat < seconds; beat += period)
            {
                double local = t - beat;
                if (local >= 0)
                {
                    value += 0.5 * Math.Exp(-local * 60) * Math.Sin(2 * Math.PI * 180 * local);
                    value += 0.1 * Math.Exp(-local * 200) * Math.Sin(2 * Math.PI * 2400 * local);
                }
            }

            double fade = Math.Min(1.0, Math.Min(t, last - t) / 0.05);
            signal[n] = (float)(value * (0.5 - (0.5 * Math.Cos(Math.PI * fade))));
        }

        return signal;
    }

    private static BeatFrontEnd Make() => new([.. Fixture.Value.GetProperty("bands").EnumerateArray().Select(band =>
        new BeatBand(band.GetProperty("first").GetInt32(), [.. band.GetProperty("weights").EnumerateArray().Select(w => (float)w.GetDouble())]))]);

    private static List<float[]> Run(BeatFrontEnd frontEnd, float[] audio, int piece = int.MaxValue)
    {
        var frames = new List<float[]>();
        for (int i = 0; i < audio.Length; i += piece)
        {
            frontEnd.Add(audio.AsSpan(i, Math.Min(piece, audio.Length - i)), (_, features) => frames.Add(features.ToArray()));
        }

        return frames;
    }

    [Fact]
    public void TheFeatures_EqualThePythonsAtEveryCheckedFrame_AndTheFramesAreMadmoms()
    {
        List<float[]> frames = Run(Make(), TestSignal(Fixture.Value.GetProperty("seconds").GetDouble(),
            Fixture.Value.GetProperty("period").GetDouble()));

        Assert.Equal(Fixture.Value.GetProperty("frames").GetInt32(), frames.Count);
        foreach (JsonElement expected in Fixture.Value.GetProperty("checked").EnumerateArray())
        {
            float[] mine = frames[expected.GetProperty("frame").GetInt32()];
            double[] theirs = [.. expected.GetProperty("features").EnumerateArray().Select(value => value.GetDouble())];
            Assert.Equal(theirs.Length, mine.Length);
            for (int i = 0; i < theirs.Length; i++)
            {
                Assert.Equal(theirs[i], mine[i], 3e-4);
            }
        }
    }

    [Fact]
    public void WhatIsGivenInPieces_IsWhatIsGivenWhole()
    {
        float[] audio = TestSignal(2.0, 0.5);

        List<float[]> whole = Run(Make(), audio);
        List<float[]> pieces = Run(Make(), audio, piece: 333);
        List<float[]> odd = Run(Make(), audio, piece: 1);

        Assert.Equal(whole.Count, pieces.Count);
        Assert.Equal(whole.Count, odd.Count);
        for (int i = 0; i < whole.Count; i++)
        {
            Assert.Equal(whole[i], pieces[i]);
            Assert.Equal(whole[i], odd[i]);
        }
    }

    [Fact]
    public void AFrameIsMadeAsSoonAsItsLastSampleArrives_AndNotBefore()
    {
        var frontEnd = Make();
        var indices = new List<long>();
        float[] audio = TestSignal(1.0, 0.5);

        // Frame n ends at sample 441 n / 2: frame 0 at the first sample, frame 1 at sample 220, frame 2 at 441.
        frontEnd.Add(audio.AsSpan(0, 1), (index, _) => indices.Add(index));
        Assert.Equal([0L], indices);
        frontEnd.Add(audio.AsSpan(1, 219), (index, _) => indices.Add(index));
        Assert.Equal([0L], indices);                                   // 220 samples heard: the 221st (index 220) has not arrived
        frontEnd.Add(audio.AsSpan(220, 1), (index, _) => indices.Add(index));
        Assert.Equal([0L, 1L], indices);
        frontEnd.Add(audio.AsSpan(221, 221), (index, _) => indices.Add(index));
        Assert.Equal([0L, 1L, 2L], indices);
        Assert.Equal(3, frontEnd.FramesProduced);
    }

    [Fact]
    public void AfterAReset_TheFramesStartOverFromZero_WithNoMemoryOfTheRiseBefore()
    {
        float[] audio = TestSignal(1.0, 0.5);
        var frontEnd = Make();
        List<float[]> first = Run(frontEnd, audio);

        frontEnd.Reset();
        List<float[]> second = Run(frontEnd, audio);

        Assert.Equal(first.Count, second.Count);
        for (int i = 0; i < first.Count; i++)
        {
            Assert.Equal(first[i], second[i]);
        }

        Assert.All(first[0].Skip(first[0].Length / 2), rise => Assert.Equal(0f, rise));     // the first frame has no frame before it to rise from
    }
}

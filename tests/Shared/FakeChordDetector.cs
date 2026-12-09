// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TestSupport;

/// <summary>
/// A chord model that reads a level, not music: a sound of constant level <c>(class + 1) / 100</c> is chord <c>class</c>, and silence is no chord.
/// The frame is the level at
/// its centre sample (band 0) and the network answers the class of the middle frame of its window with a score of 10, so a test knows exactly which
/// chord every moment of
/// its audio is and when each could first be answered.
/// </summary>
internal sealed class FakeChordDetector : IChordDetector
{
    public int SampleRate => 22050;

    public int FrameSamples => 4096;

    public int HopSamples => 2205;

    public int Bands => 113;

    public int Field => 23;

    /// <summary>Frames the spectrogram has been asked for, in all.</summary>
    public int FramesComputed { get; private set; }

    /// <summary>Every window the network has been given, in order, as handed over (frames in time order, band 0 holding the level of each).</summary>
    public List<float[]> Windows { get; } = [];

    /// <summary>The level that makes a sound chord <paramref name="chordClass"/>.</summary>
    public static float Level(int chordClass) => (chordClass + 1) / 100f;

    public float[] Frames(ReadOnlySpan<float> audio)
    {
        int count = audio.Length < FrameSamples ? 0 : ((audio.Length - FrameSamples) / HopSamples) + 1;
        var frames = new float[count * Bands];
        for (int frame = 0; frame < count; frame++)
        {
            frames[frame * Bands] = audio[(frame * HopSamples) + (FrameSamples / 2)] * 100f;
        }

        FramesComputed += count;
        return frames;
    }

    public float[] Score(ReadOnlySpan<float> windows)
    {
        int size = Field * Bands;
        int count = windows.Length / size;
        var scores = new float[count * ChordClasses.Count];
        for (int window = 0; window < count; window++)
        {
            ReadOnlySpan<float> one = windows.Slice(window * size, size);
            Windows.Add(one.ToArray());
            float level = one[(Field / 2) * Bands];
            int chordClass = level < 0.5f ? ChordClasses.NoChord : (int)MathF.Round(level) - 1;
            scores[(window * ChordClasses.Count) + chordClass] = 10f;
        }

        return scores;
    }
}

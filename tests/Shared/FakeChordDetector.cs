// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TestSupport;

/// <summary>
/// A chord model that reads a level, not music: a sound of constant level <c>(class + 1) / 100</c> is chord <c>class</c>, and silence is no chord.
/// Each frame is the level at its centre sample, answered with a score of 10, so a test knows exactly which chord every moment of its audio is.
/// The frames at a window's ends answer as the others do; <see cref="Windows"/> says what each call was handed.
/// </summary>
internal sealed class FakeChordDetector : IChordDetector
{
    public int SampleRate => 22050;

    public int FrameSamples => 4096;

    public int HopSamples => 2205;

    public int WindowFrames => 60;

    public int EdgeFrames => 5;

    /// <summary>The audio of every window the model has been given, in order.</summary>
    public List<float[]> Windows { get; } = [];

    /// <summary>What the model says of the key at every frame, or <c>null</c> for a model that only knows chords.</summary>
    public MusicalKey? Key { get; init; }

    /// <summary>The level that makes a sound chord <paramref name="chordClass"/>.</summary>
    public static float Level(int chordClass) => (chordClass + 1) / 100f;

    public ChordFrames Score(ReadOnlySpan<float> audio)
    {
        Windows.Add(audio.ToArray());
        int frames = ((audio.Length - FrameSamples) / HopSamples) + 1;
        var chords = new float[frames * ChordClasses.Count];
        var keys = new float[Key is null ? 0 : frames * MusicalKey.Count];
        for (int frame = 0; frame < frames; frame++)
        {
            float level = audio[(frame * HopSamples) + (FrameSamples / 2)] * 100f;
            int chordClass = level < 0.5f ? ChordClasses.NoChord : (int)MathF.Round(level) - 1;
            chords[(frame * ChordClasses.Count) + chordClass] = 10f;
            for (int key = 0; Key is { } sure && key < MusicalKey.Count; key++)
            {
                keys[(frame * MusicalKey.Count) + key] = key == sure.Index ? -0.01f : -8f;
            }
        }

        return new ChordFrames(chords, keys);
    }
}

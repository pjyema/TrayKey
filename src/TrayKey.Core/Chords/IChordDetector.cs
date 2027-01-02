// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>
/// A chord model, as <see cref="ChordOffline"/> needs it: a window of audio in, and for every frame of it a score for each of the 25 classes
/// (<see cref="ChordClasses"/>) out. Implemented over ONNX Runtime by <c>TrayKey.ChordDetection</c>; tests use a fake.
/// </summary>
/// <remarks>Not thread-safe: a detector (its own ONNX sessions) belongs to the one analysis that uses it, as the key's does.</remarks>
public interface IChordDetector
{
    /// <summary>The rate of the audio <see cref="Score"/> reads: the buffer's, 22,050 Hz.</summary>
    int SampleRate { get; }

    /// <summary>Samples one frame looks at, the middle one being the moment it stands for.</summary>
    int FrameSamples { get; }

    /// <summary>Samples between frames: 2,205 (0.1 s).</summary>
    int HopSamples { get; }

    /// <summary>The most frames a window holds, and what every window of a longer file does hold.</summary>
    int WindowFrames { get; }

    /// <summary>Frames at each end of a window that hear too little of what is beyond it: where the music goes on, the next window answers for
    /// them.</summary>
    int EdgeFrames { get; }

    /// <summary>
    /// The scores of the frames of <paramref name="audio"/>, from one to <see cref="WindowFrames"/> of them: <c>n</c> frames are exactly
    /// <c>(n - 1) * HopSamples + FrameSamples</c> samples, and frame <c>i</c> spans <c>FrameSamples</c> of them from <c>i * HopSamples</c> on. A file
    /// shorter than a window is given at its own length, because silence after it would change how loud its music seems.
    /// </summary>
    ChordFrames Score(ReadOnlySpan<float> audio);
}

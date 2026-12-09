// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>
/// The chord model, as <see cref="ChordOffline"/> needs it: audio in, spectrogram frames out, and 23-frame windows of those in, a score for each
/// of the 25 classes (<see cref="ChordClasses"/>) out. Two calls, not one, because the caller fills in what a window is missing, which only the
/// frames, not the audio, allow. Implemented over ONNX Runtime by <c>TrayKey.ChordDetection</c>; tests use a fake.
/// </summary>
/// <remarks>Not thread-safe: a detector (one ONNX session each) belongs to the one analysis that uses it, as the key's does.</remarks>
public interface IChordDetector
{
    /// <summary>The rate of the audio <see cref="Frames"/> reads: the buffer's, 22,050 Hz.</summary>
    int SampleRate { get; }

    /// <summary>Samples in one spectrogram frame: 4,096 (0.186 s).</summary>
    int FrameSamples { get; }

    /// <summary>Samples between frames: 2,205 (0.1 s).</summary>
    int HopSamples { get; }

    /// <summary>Spectrogram bands in a frame: 113.</summary>
    int Bands { get; }

    /// <summary>Frames the network reads for one: 23, 11 either side of the one it labels.</summary>
    int Field { get; }

    /// <summary>
    /// The spectrogram of <paramref name="audio"/>: frame <c>i</c> spans samples <c>i * HopSamples</c> to <c>i * HopSamples + FrameSamples</c>, not
    /// centred, and there are
    /// <c>(audio.Length - FrameSamples) / HopSamples + 1</c> of them (none for shorter audio). Returns <c>frames * Bands</c> values, a frame after a
    /// frame.
    /// </summary>
    float[] Frames(ReadOnlySpan<float> audio);

    /// <summary>
    /// The score of each class for each of the <c>n</c> windows in <paramref name="windows"/> (<c>n * Field * Bands</c> values, frames in time
    /// order): <c>n * 25</c>
    /// values, <c>n</c> rows of the classes in <see cref="ChordClasses"/>' order.
    /// </summary>
    float[] Score(ReadOnlySpan<float> windows);
}

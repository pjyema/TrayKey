// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;

namespace TrayKey.ChordDetection;

/// <summary>How many frames the audio given to <see cref="IChordDetector.Score"/> holds.</summary>
internal static class ChordWindow
{
    /// <exception cref="ArgumentException">It is not a whole number of frames, from one to a window's.</exception>
    public static int Frames(IChordDetector detector, int samples)
    {
        int beyondFirst = samples - detector.FrameSamples;
        int frames = (beyondFirst / detector.HopSamples) + 1;
        return beyondFirst >= 0 && beyondFirst % detector.HopSamples == 0 && frames <= detector.WindowFrames
            ? frames
            : throw new ArgumentException($"{samples} samples are not from 1 to {detector.WindowFrames} whole frames.", nameof(samples));
    }
}

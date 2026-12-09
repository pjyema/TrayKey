// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>A managed decoder that hands back interleaved float samples at the file's own rate, for <see cref="DecodedWaveStream"/>.</summary>
internal interface IPcmDecoder : IDisposable
{
    int SampleRate { get; }

    int Channels { get; }

    /// <summary>Frames (one sample per channel) in the file.</summary>
    long TotalFrames { get; }

    /// <summary>Fills <paramref name="buffer"/> with interleaved samples, a whole number of frames; returns the count, 0 at the end.</summary>
    int Read(float[] buffer, int count);

    void SeekToFrame(long frame);
}

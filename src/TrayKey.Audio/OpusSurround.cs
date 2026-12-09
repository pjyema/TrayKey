// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>The channel layout of an Opus file with 3 to 8 channels (mapping family 1, in Vorbis channel order), and the stereo mix of it.
/// Playback needs two channels whatever the file has, since a stereo output may refuse a 5.1 stream, and analysis folds to mono anyway.</summary>
internal sealed record OpusSurround(int Channels, int Streams, int Coupled, byte[] Mapping)
{
    private const float Half = 0.7071f;

    // Per channel, its weight into the left and right of the mix: Vorbis order is front left, [centre], front right, then the sides and rears,
    // and the low-frequency channel last when there is one. That channel is left out: it would only add rumble to a key and a tempo.
    private static readonly float[][] Left =
    [
        [], [], [],
        [1, Half, 0],
        [1, 0, Half, 0],
        [1, Half, 0, Half, 0],
        [1, Half, 0, Half, 0, 0],
        [1, Half, 0, Half, 0, 0.5f, 0],
        [1, Half, 0, Half, 0, Half, 0, 0],
    ];

    private static readonly float[][] Right =
    [
        [], [], [],
        [0, Half, 1],
        [0, 1, 0, Half],
        [0, Half, 1, 0, Half],
        [0, Half, 1, 0, Half, 0],
        [0, Half, 1, 0, Half, 0.5f, 0],
        [0, Half, 1, 0, Half, 0, Half, 0],
    ];

    /// <summary>Mixes interleaved frames of <see cref="Channels"/> channels down to interleaved stereo.</summary>
    public float[] ToStereo(float[] source, int frames)
    {
        float[] left = Left[Channels];
        float[] right = Right[Channels];
        float scale = 1f / left.Sum();
        float[] result = new float[frames * 2];
        for (int frame = 0; frame < frames; frame++)
        {
            float l = 0;
            float r = 0;
            int at = frame * Channels;
            for (int channel = 0; channel < Channels; channel++)
            {
                l += source[at + channel] * left[channel];
                r += source[at + channel] * right[channel];
            }

            result[frame * 2] = l * scale;
            result[(frame * 2) + 1] = r * scale;
        }

        return result;
    }
}

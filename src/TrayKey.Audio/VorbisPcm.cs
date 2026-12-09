// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NVorbis;

namespace TrayKey.Audio;

internal sealed class VorbisPcm : IPcmDecoder
{
    private readonly VorbisReader reader;

    public VorbisPcm(Stream stream)
    {
        reader = new VorbisReader(stream, closeOnDispose: true);
    }

    public int SampleRate => reader.SampleRate;

    public int Channels => reader.Channels;

    public long TotalFrames => reader.TotalSamples;

    public int Read(float[] buffer, int count) => reader.ReadSamples(buffer, 0, count);

    public void SeekToFrame(long frame) => reader.SamplePosition = frame;

    public void Dispose() => reader.Dispose();
}

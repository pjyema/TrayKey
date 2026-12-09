// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Wave;

namespace TrayKey.Audio;

/// <summary>Presents a managed decoder as a 32-bit float <see cref="WaveStream"/> at the file's own sample rate, so the one resampling a file gets is
/// <see cref="MonoResampler"/>'s (analysis) or the output's own (playback), with no 16-bit step between.</summary>
internal sealed class DecodedWaveStream : WaveStream
{
    private readonly IPcmDecoder decoder;
    private readonly WaveFormat format;
    private float[] scratch = new float[8192];
    private long position;

    public DecodedWaveStream(IPcmDecoder decoder)
    {
        this.decoder = decoder;
        format = WaveFormat.CreateIeeeFloatWaveFormat(decoder.SampleRate, decoder.Channels);
    }

    public override WaveFormat WaveFormat => format;

    public override long Length => decoder.TotalFrames * format.BlockAlign;

    public override long Position
    {
        get => position;
        set
        {
            long frame = Math.Clamp(value / format.BlockAlign, 0, decoder.TotalFrames);
            decoder.SeekToFrame(frame);
            position = frame * format.BlockAlign;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int samples = count / sizeof(float);
        samples -= samples % format.Channels;
        if (scratch.Length < samples)
        {
            scratch = new float[samples];
        }

        int got = decoder.Read(scratch, samples);
        Buffer.BlockCopy(scratch, 0, buffer, offset, got * sizeof(float));
        position += (long)got * sizeof(float);
        return got * sizeof(float);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            decoder.Dispose();
        }

        base.Dispose(disposing);
    }
}

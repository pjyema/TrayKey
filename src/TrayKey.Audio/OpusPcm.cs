// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Concentus;
using Concentus.Oggfile;
using Concentus.Structs;

namespace TrayKey.Audio;

/// <summary>Opus in an Ogg file, decoded to float at 48 kHz (what Opus always decodes at). The decoder is driven here, from the raw packets,
/// because the Ogg reader's own decode returns 16-bit. The header's pre-skip is dropped, as the format asks.</summary>
internal sealed class OpusPcm : IPcmDecoder
{
    public const int DecodeRate = 48000;
    private const int MaxFrameSize = 5760;

    private readonly Stream stream;
    private OpusOggReadStream ogg;
    private readonly IOpusDecoder decoder;
    private readonly IOpusMultiStreamDecoder? multistream;
    private readonly OpusSurround? surround;
    private readonly int sourceChannels;
    private readonly int preSkip;
    private float[] pending = [];
    private int pendingOffset;
    private int toDiscard;
    private byte[]? held;

    public OpusPcm(Stream stream, int channels, int preSkip, OpusSurround? surround = null)
    {
        this.stream = stream;
        this.preSkip = preSkip;
        this.surround = surround;
        sourceChannels = channels;
        Channels = Math.Min(channels, 2);

        // The Ogg reader wants a decoder only to read the headers with; a surround file is decoded by the multistream one.
        decoder = OpusCodecFactory.CreateDecoder(DecodeRate, Channels);
        if (surround is not null)
        {
            multistream = OpusCodecFactory.CreateMultiStreamDecoder(DecodeRate, channels, surround.Streams, surround.Coupled, surround.Mapping);
        }

        ogg = new OpusOggReadStream(decoder, stream);
        toDiscard = preSkip;
        TotalFrames = Math.Max(0, ogg.GranuleCount - preSkip);
        if (TotalFrames == 0)
        {
            // A file cut off before its last page has no length to read; it is as unreadable as a truncated MP3 header.
            throw new InvalidDataException("The Opus file holds no audio.");
        }
    }

    public int SampleRate => DecodeRate;

    public int Channels { get; }

    public long TotalFrames { get; }

    public int Read(float[] buffer, int count)
    {
        int written = 0;
        while (written < count)
        {
            if (pendingOffset >= pending.Length && !Refill())
            {
                break;
            }

            int take = Math.Min(count - written, pending.Length - pendingOffset);
            Array.Copy(pending, pendingOffset, buffer, written, take);
            pendingOffset += take;
            written += take;
        }

        return written - (written % Channels);
    }

    public void SeekToFrame(long frame)
    {
        // The Ogg reader's own seek is unreliable (it can leave no packet to read), so start again from the top and step over packets by
        // their length, which costs only the parsing. Opus needs about 80 ms of earlier audio to settle after a jump; that much is decoded and
        // thrown away.
        long target = frame + preSkip;
        long start = Math.Max(0, target - (DecodeRate / 12));
        stream.Position = 0;
        ogg = new OpusOggReadStream(decoder, stream);
        decoder.ResetState();
        multistream?.ResetState();
        pending = [];
        pendingOffset = 0;
        held = null;

        long reached = 0;
        while (ogg.HasNextPacket && ogg.ReadNextRawPacket() is { } packet)
        {
            int length = OpusPacketInfo.GetNumSamples(packet, DecodeRate);
            if (reached + length > start)
            {
                held = packet;
                break;
            }

            reached += length;
        }

        toDiscard = (int)Math.Clamp(target - reached, 0, int.MaxValue);
    }

    public void Dispose()
    {
        ogg.Close();
        stream.Dispose();
    }

    private bool Refill()
    {
        while (held is not null || ogg.HasNextPacket)
        {
            byte[]? packet = held ?? ogg.ReadNextRawPacket();
            held = null;
            if (packet is null)
            {
                return false;
            }

            float[] frames = new float[MaxFrameSize * sourceChannels];
            int got = multistream is null
                ? decoder.Decode(packet, frames, MaxFrameSize, false)
                : multistream.DecodeMultistream(packet, frames, MaxFrameSize, false);
            if (surround is not null)
            {
                frames = surround.ToStereo(frames, got);
            }

            int skip = Math.Min(toDiscard, got);
            toDiscard -= skip;
            if (got - skip <= 0)
            {
                continue;
            }

            pending = frames[(skip * Channels)..(got * Channels)];
            pendingOffset = 0;
            return true;
        }

        return false;
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using NAudio.Wave;

namespace TrayKey.Audio;

/// <summary>Opens a file the one way both analysis and playback decode it, so they cannot disagree. Windows' own codecs do not reliably include Ogg
/// Vorbis or Opus (they may need a Store extension), so those two are decoded by managed code, chosen by what the file holds rather than its name.
/// Anything else goes to Media Foundation, as before.</summary>
public static class AudioFileOpener
{
    private static readonly byte[] OpusHead = "OpusHead"u8.ToArray();
    private static readonly byte[] VorbisHead = [0x01, 0x76, 0x6F, 0x72, 0x62, 0x69, 0x73];

    /// <summary>Opens <paramref name="path"/> for reading as a stream of PCM. <paramref name="requestFloat"/> asks Media Foundation for float output
    /// (a request, not a guarantee); the managed decoders always give float.</summary>
    [SupportedOSPlatform("windows6.1")]
    public static WaveStream Open(string path, bool requestFloat)
    {
        string extension = Path.GetExtension(path);
        if (extension.Equals(".ogg", StringComparison.OrdinalIgnoreCase) || extension.Equals(".opus", StringComparison.OrdinalIgnoreCase))
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
            try
            {
                return OpenManaged(stream) ?? throw new InvalidDataException("This is not an Ogg Vorbis or Opus file.");
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        var settings = new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = requestFloat };
        return new MediaFoundationReader(path, settings);
    }

    private static DecodedWaveStream? OpenManaged(Stream stream)
    {
        // The first Ogg page of either codec is one packet: 27 bytes of page header, one segment entry, then the codec's own header.
        byte[] head = new byte[64];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        if (read < 47 || head[0] != 'O' || head[1] != 'g' || head[2] != 'g' || head[3] != 'S')
        {
            return null;
        }

        try
        {
            if (head.AsSpan(28).StartsWith(OpusHead))
            {
                // OpusHead: magic (8), version (1), channels (1), pre-skip (2), rate (4), gain (2), mapping family (1).
                // Family 1 adds the stream count (1), coupled count (1) and one mapping byte per channel.
                int channels = head[37];
                int preSkip = head[38] | (head[39] << 8);
                OpusSurround? surround = null;
                if (head[46] == 1 && channels is >= 3 and <= 8)
                {
                    surround = new OpusSurround(channels, head[47], head[48], head[49..(49 + channels)]);
                }
                else if (channels is < 1 or > 2 || head[46] != 0)
                {
                    throw new NotSupportedException("This channel layout of Opus is not supported.");
                }

                return new DecodedWaveStream(new OpusPcm(stream, channels, preSkip, surround));
            }

            if (head.AsSpan(28).StartsWith(VorbisHead))
            {
                return new DecodedWaveStream(new VorbisPcm(stream));
            }
        }
        catch (Exception exception) when (exception is not (NotSupportedException or InvalidDataException or IOException or OutOfMemoryException))
        {
            // A decoder library's own errors for a damaged file are a bad file like any other.
            throw new InvalidDataException("The audio data is damaged.", exception);
        }

        return null;
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Text;

namespace TrayKey.Cli;

/// <summary>Reads a FLAC file's key tag from its Vorbis comments, which Windows' property system does not expose: DJ software and
/// Mixed In Key write it as <c>INITIALKEY</c> (some as <c>KEY</c>). Only the metadata blocks at the start of the file are
/// read, never the audio.</summary>
internal static class FlacTags
{
    private const int VorbisCommentBlock = 4;

    public static string? InitialKey(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            return InitialKey(stream);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The key tag of a FLAC stream positioned at its start, or null. Malformed metadata gives null, never throws.</summary>
    public static string? InitialKey(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Span<byte> marker = stackalloc byte[4];
        if (!TryRead(stream, marker) || !marker.SequenceEqual("fLaC"u8))
        {
            return null;
        }

        Span<byte> header = stackalloc byte[4];
        bool last = false;
        while (!last && TryRead(stream, header))
        {
            last = (header[0] & 0x80) != 0;
            int type = header[0] & 0x7F;
            int length = (header[1] << 16) | (header[2] << 8) | header[3];
            if (type != VorbisCommentBlock)
            {
                if (!stream.CanSeek || stream.Position + length > stream.Length)
                {
                    return null;
                }

                stream.Seek(length, SeekOrigin.Current);
                continue;
            }

            byte[] block = new byte[length];
            return TryRead(stream, block) ? FindKey(block) : null;
        }

        return null;
    }

    /// <summary>A Vorbis comment block: a vendor string, then a count of <c>NAME=value</c> entries, every length a 32-bit
    /// little-endian number. <c>INITIALKEY</c> wins over <c>KEY</c> when both are there.</summary>
    private static string? FindKey(ReadOnlySpan<byte> block)
    {
        int position = 0;
        if (!TrySkipString(block, ref position) || !TryReadInt(block, ref position, out int count))
        {
            return null;
        }

        string? key = null;
        for (int i = 0; i < count; i++)
        {
            if (!TryReadInt(block, ref position, out int length) || length < 0 || position + length > block.Length)
            {
                return key;
            }

            string entry = Encoding.UTF8.GetString(block.Slice(position, length));
            position += length;
            int equals = entry.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            string name = entry[..equals];
            string value = entry[(equals + 1)..].Trim();
            if (value.Length == 0)
            {
                continue;
            }

            if (name.Equals("INITIALKEY", StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }

            if (name.Equals("KEY", StringComparison.OrdinalIgnoreCase))
            {
                key ??= value;
            }
        }

        return key;
    }

    private static bool TrySkipString(ReadOnlySpan<byte> block, ref int position)
    {
        if (!TryReadInt(block, ref position, out int length) || length < 0 || position + length > block.Length)
        {
            return false;
        }

        position += length;
        return true;
    }

    private static bool TryReadInt(ReadOnlySpan<byte> block, ref int position, out int value)
    {
        value = 0;
        if (position + 4 > block.Length)
        {
            return false;
        }

        value = BinaryPrimitives.ReadInt32LittleEndian(block[position..]);
        position += 4;
        return true;
    }

    private static bool TryRead(Stream stream, Span<byte> buffer)
    {
        try
        {
            stream.ReadExactly(buffer);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }
}

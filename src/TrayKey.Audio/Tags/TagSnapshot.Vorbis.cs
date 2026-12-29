// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TrayKey.Audio.Tags;

/// <content>FLAC (metadata blocks, then the frames) and Ogg Vorbis and Opus (packets in pages), which keep their tags as Vorbis comments.
/// </content>
internal sealed partial class TagSnapshot
{
    private const int PaddingBlock = 1;
    private const int CommentBlock = 4;

    private void ReadFlac(Stream file)
    {
        long start = file.Position;
        if (ReadId3(file))
        {
            long end = file.Position;
            file.Position = start;
            facts.Add("leading|" + Hash(file, end - start));
        }

        if (Latin1(Read(file, 4)) != "fLaC")
        {
            throw new InvalidDataException("This is not a FLAC file.");
        }

        bool first = true, last = false;
        while (!last)
        {
            byte[] header = Read(file, 4);
            last = (header[0] & 0x80) != 0;
            int type = header[0] & 0x7F;
            byte[] block = Read(file, (header[1] << 16) | (header[2] << 8) | header[3]);
            if (first)
            {
                facts.Add("first block|" + type);
                first = false;
            }

            if (type == CommentBlock)
            {
                ReadComments(block);
            }
            else if (type != PaddingBlock)
            {
                facts.Add($"block|{type}|{Hash(block)}");
            }
        }

        facts.Add("audio|" + Hash(file, file.Length - file.Position));
    }

    /// <summary>A Vorbis comment list: the vendor string and every <c>NAME=value</c> but the two written. Returns how many bytes it took.
    /// </summary>
    private int ReadComments(ReadOnlySpan<byte> block)
    {
        int position = 0;
        facts.Add("vendor|" + Hash(Next(block, ref position)));
        int count = Number(block, ref position);
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = Next(block, ref position);
            int equals = entry.IndexOf((byte)'=');
            if (equals < 0)
            {
                facts.Add("comment|" + Hash(entry));
                continue;
            }

            // Names are case-insensitive, and an entry with no value says nothing.
            string name = Encoding.ASCII.GetString(entry[..equals]).ToUpperInvariant();
            if (name is not ("INITIALKEY" or "BPM") && equals + 1 < entry.Length)
            {
                facts.Add($"comment|{name}|{Hash(entry[(equals + 1)..])}");
            }
        }

        return position;

        static int Number(ReadOnlySpan<byte> bytes, ref int at)
        {
            if (at + 4 > bytes.Length)
            {
                throw new InvalidDataException("The comment list is cut short.");
            }

            int number = BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
            at += 4;
            return number;
        }

        static ReadOnlySpan<byte> Next(ReadOnlySpan<byte> bytes, ref int at)
        {
            int length = Number(bytes, ref at);
            if (length < 0 || length > bytes.Length - at)
            {
                throw new InvalidDataException("A comment is longer than its list.");
            }

            ReadOnlySpan<byte> found = bytes.Slice(at, length);
            at += length;
            return found;
        }
    }

    private void ReadOgg(Stream file)
    {
        var streams = new Dictionary<int, OggStream>();
        byte[] header = new byte[27];
        while (file.Position < file.Length)
        {
            file.ReadExactly(header);
            if (Latin1(header.AsSpan(0, 4)) != "OggS" || header[4] != 0)
            {
                throw new InvalidDataException("This is not an Ogg file, or a page of it is damaged.");
            }

            byte[] table = Read(file, header[26]);
            byte[] data = Read(file, table.Sum(length => length));
            CheckPage(header, table, data);

            long granule = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(6));
            int serial = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(14));
            uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(18));
            if (!streams.TryGetValue(serial, out OggStream? stream))
            {
                streams[serial] = stream = new OggStream(serial);
            }

            // A page out of step is a hole to a decoder.
            if (stream.NextSequence is { } expected && sequence != expected)
            {
                facts.Add($"gap|{serial}|{stream.Gaps++}");
            }

            stream.NextSequence = sequence + 1;
            if ((header[5] & 0x04) != 0)
            {
                facts.Add("end|" + serial);
            }

            if (granule > 0)
            {
                stream.Granules.AppendData(header, 6, 8);
            }

            int at = 0;
            foreach (byte length in table)
            {
                stream.Packet.Write(data, at, length);
                at += length;
                if (length < 255)
                {
                    EndPacket(stream);
                }
            }
        }

        if (streams.Count == 0)
        {
            throw new InvalidDataException("This is not an Ogg file.");
        }

        foreach (OggStream stream in streams.Values)
        {
            facts.Add($"packets|{stream.Serial}|{stream.Count}|{Convert.ToHexString(stream.Packets.GetHashAndReset())}");
            facts.Add($"granules|{stream.Serial}|{Convert.ToHexString(stream.Granules.GetHashAndReset())}");
            stream.Dispose();
        }
    }

    /// <summary>The second packet of a Vorbis or Opus stream is its comments; every other packet is the sound or what it takes to decode it.
    /// </summary>
    private void EndPacket(OggStream stream)
    {
        ReadOnlySpan<byte> packet = stream.Packet.GetBuffer().AsSpan(0, (int)stream.Packet.Length);
        if (stream.Count == 1 && packet.StartsWith("OpusTags"u8))
        {
            ReadOnlySpan<byte> after = packet[(8 + ReadComments(packet[8..]))..];

            // Opus allows data after the comments. Zeros are padding, and a lone 1 marks data to keep with no data in it.
            if (after.ContainsAnyExcept((byte)0) && !(after.Length == 1 && after[0] == 1))
            {
                facts.Add("after comments|" + Hash(after));
            }
        }
        else if (stream.Count == 1 && packet.StartsWith("\u0003vorbis"u8))
        {
            ReadComments(packet[7..]);
        }
        else
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, packet.Length);
            stream.Packets.AppendData(length);
            stream.Packets.AppendData(packet);
        }

        stream.Count++;
        stream.Packet.SetLength(0);
    }

    /// <summary>A page carries its own checksum; a decoder drops one that does not match.</summary>
    private static void CheckPage(byte[] header, byte[] table, byte[] data)
    {
        uint stated = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(22));
        Span<byte> zeroed = stackalloc byte[27];
        header.CopyTo(zeroed);
        zeroed.Slice(22, 4).Clear();

        uint crc = Crc(Crc(Crc(0, zeroed), table), data);
        if (crc != stated)
        {
            throw new InvalidDataException("A page of the Ogg file does not match its checksum.");
        }

        static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
        {
            foreach (byte value in bytes)
            {
                crc = (crc << 8) ^ OggCrcTable[(crc >> 24) ^ value];
            }

            return crc;
        }
    }

    private static readonly uint[] OggCrcTable = [.. Enumerable.Range(0, 256).Select(index =>
    {
        uint value = (uint)index << 24;
        for (int bit = 0; bit < 8; bit++)
        {
            value = (value & 0x80000000) != 0 ? (value << 1) ^ 0x04C11DB7 : value << 1;
        }

        return value;
    })];

    private sealed class OggStream(int serial) : IDisposable
    {
        public int Serial { get; } = serial;

        public MemoryStream Packet { get; } = new();

        public IncrementalHash Packets { get; } = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public IncrementalHash Granules { get; } = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public int Count { get; set; }

        public int Gaps { get; set; }

        public uint? NextSequence { get; set; }

        public void Dispose()
        {
            Packet.Dispose();
            Packets.Dispose();
            Granules.Dispose();
        }
    }
}

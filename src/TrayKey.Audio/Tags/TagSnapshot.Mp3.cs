// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Text;

namespace TrayKey.Audio.Tags;

/// <content>MP3: the frames of the ID3v2 tag at the front, then every byte after it (the audio and any tags at the end).</content>
internal sealed partial class TagSnapshot
{
    private const string Id3VersionFact = "id3v2|";
    private const string Id3v1Fact = "id3v1";

    private static readonly string[] Id3v1Frames = ["TIT2", "TPE1", "TALB", "TYER", "TDRC", "TRCK", "TCON", "COMM"];

    private void ReadMp3(Stream file)
    {
        bool tagged = ReadId3(file);

        byte[] head = new byte[8];
        int read = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        file.Position -= read;
        string start = Latin1(head.AsSpan(0, read));
        if (start.StartsWith("fLaC", StringComparison.Ordinal) || start.StartsWith("OggS", StringComparison.Ordinal)
            || start.StartsWith("RIFF", StringComparison.Ordinal) || (read == 8 && start[4..] == "ftyp")
            || (!tagged && !(read >= 2 && head[0] == 0xFF && (head[1] & 0xE0) == 0xE0)))
        {
            throw new InvalidDataException("This is not an MP3 file.");
        }

        long audio = file.Position;
        if (file.Length - audio >= 128)
        {
            file.Position = file.Length - 128;
            if (Latin1(Read(file, 3)) == "TAG")
            {
                facts.Add(Id3v1Fact);
            }

            file.Position = audio;
        }

        facts.Add("audio|" + Hash(file, file.Length - audio));
    }

    /// <summary>Reads an ID3v2 tag at the stream's position and leaves the position after it; says whether there was one.</summary>
    private bool ReadId3(Stream file)
    {
        byte[] header = new byte[10];
        long start = file.Position;
        if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length || Latin1(header.AsSpan(0, 3)) != "ID3")
        {
            file.Position = start;
            return false;
        }

        int version = header[3], flags = header[5], size = SyncSafe(header.AsSpan(6, 4));
        if (version is < 2 or > 4)
        {
            throw new InvalidDataException("An ID3 tag of an unknown version.");
        }

        byte[] body = Read(file, size);
        if (version < 4 && (flags & 0x80) != 0)
        {
            body = Resynchronise(body);
        }

        facts.Add(Id3VersionFact + version);
        int position = 0;
        if (version > 2 && (flags & 0x40) != 0 && body.Length >= 4)
        {
            position = version == 3 ? 4 + BinaryPrimitives.ReadInt32BigEndian(body) : SyncSafe(body.AsSpan(0, 4));
        }

        ReadFrames(body, position, version, unsynchronised: (flags & 0x80) != 0);
        if (version == 4 && (flags & 0x10) != 0)
        {
            file.Position += 10;       // the footer
        }

        return true;
    }

    private void ReadFrames(byte[] body, int position, int version, bool unsynchronised)
    {
        int idLength = version == 2 ? 3 : 4, headerLength = version == 2 ? 6 : 10;
        while (position >= 0 && position + headerLength <= body.Length && body[position] != 0)
        {
            string id = Latin1(body.AsSpan(position, idLength));
            ReadOnlySpan<byte> sizeBytes = body.AsSpan(position + idLength, version == 2 ? 3 : 4);
            int length = version switch
            {
                2 => (sizeBytes[0] << 16) | (sizeBytes[1] << 8) | sizeBytes[2],
                3 => BinaryPrimitives.ReadInt32BigEndian(sizeBytes),
                _ => SyncSafe(sizeBytes),
            };
            int flags = version == 2 ? 0 : BinaryPrimitives.ReadUInt16BigEndian(body.AsSpan(position + 8, 2));
            position += headerLength;
            if (length < 0 || length > body.Length - position)
            {
                throw new InvalidDataException("An ID3 frame is longer than its tag.");
            }

            byte[] content = body[position..(position + length)];
            position += length;

            if (version == 4)
            {
                if (unsynchronised || (flags & 0x02) != 0)
                {
                    content = Resynchronise(content);
                }

                if ((flags & 0x01) != 0 && content.Length >= 4)
                {
                    content = content[4..];     // the data length indicator
                }

                flags &= ~0x03;
            }

            if (id is not ("TKEY" or "TBPM" or "TKE" or "TBP"))
            {
                facts.Add($"frame|{id}|{flags:x4}|{Describe(id, content)}");
            }
        }
    }

    /// <summary>What a frame says: its text for the text kinds, its parts for a rating, and its bytes for everything else.</summary>
    private static string Describe(string id, byte[] content)
    {
        if (id is "POPM" or "POP")
        {
            int end = Array.IndexOf(content, (byte)0);
            if (end >= 0 && end + 1 < content.Length)
            {
                ulong plays = 0;
                foreach (byte part in content.AsSpan(end + 2))
                {
                    plays = (plays << 8) | part;
                }

                return $"{Hash(content.AsSpan(0, end))}|{content[end + 1]}|{plays}";
            }
        }

        bool comment = id is "COMM" or "COM" or "USLT" or "ULT";
        int skip = comment ? 4 : 1;
        if ((!comment && !id.StartsWith('T')) || content.Length < skip || content[0] > 3)
        {
            return Hash(content);
        }

        ReadOnlySpan<byte> text = content.AsSpan(skip);
        Encoding encoding = content[0] switch
        {
            0 => Encoding.Latin1,
            1 => text.Length >= 2 && text[0] == 0xFE && text[1] == 0xFF ? Encoding.BigEndianUnicode : Encoding.Unicode,
            2 => Encoding.BigEndianUnicode,
            _ => Encoding.UTF8,
        };
        List<string> parts = [.. encoding.GetString(text).Split('\0').Select(part => part.Trim('\uFEFF', '\uFFFE'))];
        while (parts.Count > 0 && parts[^1].Length == 0)
        {
            parts.RemoveAt(parts.Count - 1);
        }

        string language = comment ? Latin1(content.AsSpan(1, 3)) : string.Empty;
        return language + "|" + string.Join('\u0001', parts);
    }

    private static int SyncSafe(ReadOnlySpan<byte> bytes) =>
        ((bytes[0] & 0x7F) << 21) | ((bytes[1] & 0x7F) << 14) | ((bytes[2] & 0x7F) << 7) | (bytes[3] & 0x7F);

    /// <summary>Takes out the zero that unsynchronisation puts after each 0xFF.</summary>
    private static byte[] Resynchronise(byte[] bytes)
    {
        var plain = new List<byte>(bytes.Length);
        for (int i = 0; i < bytes.Length; i++)
        {
            plain.Add(bytes[i]);
            if (bytes[i] == 0xFF && i + 1 < bytes.Length && bytes[i + 1] == 0)
            {
                i++;
            }
        }

        return [.. plain];
    }
}

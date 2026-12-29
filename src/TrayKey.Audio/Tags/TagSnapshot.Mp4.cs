// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Text;

namespace TrayKey.Audio.Tags;

/// <content>MP4: every atom but free space, the metadata items one by one, the audio data, and where each chunk of it starts inside that data
/// (the offsets in the file move when the tags grow).</content>
internal sealed partial class TagSnapshot
{
    private void ReadMp4(Stream file)
    {
        var data = new List<(long Start, long Length)>();
        var chunks = new List<(string Table, long[] Offsets)>();
        bool first = true;
        int tracks = 0;
        Walk(0, file.Length, string.Empty);

        foreach ((string table, long[] offsets) in chunks)
        {
            var places = new StringBuilder();
            foreach (long offset in offsets)
            {
                int index = data.FindIndex(range => offset >= range.Start && offset < range.Start + range.Length);
                if (index < 0)
                {
                    throw new InvalidDataException("A chunk of the audio starts outside the audio data.");
                }

                places.Append(index).Append(':').Append(offset - data[index].Start).Append(' ');
            }

            facts.Add($"chunks|{table}|{Hash(Encoding.ASCII.GetBytes(places.ToString()))}");
        }

        void Walk(long start, long end, string path)
        {
            long position = start;
            while (position + 8 <= end)
            {
                (string type, long header, long size) = Atom(file, position, end);
                long content = position + header, length = size - header;
                string name = path + "/" + type;
                if (first && type != "ftyp")
                {
                    throw new InvalidDataException("This is not an MP4 file.");
                }

                first = false;
                switch (type)
                {
                    case "moof":
                        throw new NotSupportedException("A fragmented MP4 file.");

                    case "trak":
                        Walk(content, position + size, $"{name}{tracks++}");
                        break;

                    case "moov" or "mdia" or "minf" or "stbl" or "udta":
                        Walk(content, position + size, name);
                        break;

                    case "meta":
                        // MP4 puts a version before the children and QuickTime does not.
                        file.Position = content;
                        byte[] peek = Read(file, Math.Min(8, length));
                        bool bare = peek.Length == 8 && Latin1(peek.AsSpan(4)) == "hdlr";
                        Walk(content + (bare ? 0 : 4), position + size, name);
                        break;

                    case "ilst":
                        ReadItems(content, position + size);
                        break;

                    // Free space, and the handler that only says the metadata is Apple's (a tag writer may make or restate it).
                    case "free" or "skip" or "wide":
                    case "hdlr" when path.EndsWith("/meta", StringComparison.Ordinal):
                        break;

                    case "mdat":
                        file.Position = content;
                        data.Add((content, length));
                        facts.Add($"audio|{data.Count}|{Hash(file, length)}");
                        break;

                    case "stco" or "co64":
                        file.Position = content;
                        chunks.Add((name, Offsets(Read(file, length), type == "stco" ? 4 : 8)));
                        break;

                    default:
                        file.Position = content;
                        facts.Add($"atom|{name}|{Hash(file, length)}");
                        break;
                }

                position += size;
            }
        }

        void ReadItems(long start, long end)
        {
            long position = start;
            while (position + 8 <= end)
            {
                (string type, long header, long size) = Atom(file, position, end);
                file.Position = position + header;
                byte[] content = Read(file, size - header);
                if (type != "tmpo" && !(type == "----" && IsKeyItem(content)))
                {
                    facts.Add($"item|{type}|{Hash(content)}");
                }

                position += size;
            }
        }
    }

    private static (string Type, long Header, long Size) Atom(Stream file, long position, long end)
    {
        file.Position = position;
        byte[] header = Read(file, 8);
        long size = BinaryPrimitives.ReadUInt32BigEndian(header), headerLength = 8;
        if (size == 1)
        {
            size = BinaryPrimitives.ReadInt64BigEndian(Read(file, 8));
            headerLength = 16;
        }
        else if (size == 0)
        {
            size = end - position;
        }

        return size < headerLength || size > end - position
            ? throw new InvalidDataException("An atom of the MP4 file has an impossible size.")
            : (Latin1(header.AsSpan(4)), headerLength, size);
    }

    private static long[] Offsets(byte[] table, int width)
    {
        int count = table.Length >= 8 ? BinaryPrimitives.ReadInt32BigEndian(table.AsSpan(4)) : -1;
        if (count < 0 || (long)count * width > table.Length - 8)
        {
            throw new InvalidDataException("A chunk table is cut short.");
        }

        return [.. Enumerable.Range(0, count).Select(i => width == 4
            ? BinaryPrimitives.ReadUInt32BigEndian(table.AsSpan(8 + (i * 4)))
            : BinaryPrimitives.ReadInt64BigEndian(table.AsSpan(8 + (i * 8))))];
    }

    /// <summary>Whether a freeform item is <c>com.apple.iTunes:initialkey</c>: its <c>mean</c> and <c>name</c> atoms each start with four bytes
    /// of version and flags.</summary>
    private static bool IsKeyItem(byte[] content)
    {
        string? mean = null, name = null;
        int position = 0;
        while (position + 12 <= content.Length)
        {
            int size = BinaryPrimitives.ReadInt32BigEndian(content.AsSpan(position));
            if (size < 12 || size > content.Length - position)
            {
                break;
            }

            string type = Latin1(content.AsSpan(position + 4, 4));
            string text = Encoding.UTF8.GetString(content, position + 12, size - 12);
            mean = type == "mean" ? text : mean;
            name = type == "name" ? text : name;
            position += size;
        }

        return mean == "com.apple.iTunes" && string.Equals(name, "initialkey", StringComparison.OrdinalIgnoreCase);
    }
}

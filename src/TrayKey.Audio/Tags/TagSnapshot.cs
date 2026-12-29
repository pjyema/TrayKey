// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security.Cryptography;
using System.Text;

namespace TrayKey.Audio.Tags;

/// <summary>
/// Everything in an audio file but its key and BPM tags, as a list of facts: a hash of the audio's bytes and one entry for every other tag,
/// picture and block. It is read from the file's own structure, without the tag library, so that what the library drops or changes while
/// rewriting a file shows as a difference. What only says where things are (padding, page numbers, atom sizes) is left out, and so is how
/// a text is encoded where its value is the same.
/// </summary>
internal sealed partial class TagSnapshot
{
    private const int LargestBlock = 64 * 1024 * 1024;

    private readonly List<string> facts = [];

    private TagSnapshot()
    {
    }

    public static TagSnapshot Of(string path, AudioTagFormat format)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536);
        var snapshot = new TagSnapshot();
        switch (format)
        {
            case AudioTagFormat.Mp3:
                snapshot.ReadMp3(file);
                break;
            case AudioTagFormat.Flac:
                snapshot.ReadFlac(file);
                break;
            case AudioTagFormat.OggVorbis:
            case AudioTagFormat.Opus:
                snapshot.ReadOgg(file);
                break;
            case AudioTagFormat.M4a:
                snapshot.ReadMp4(file);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format.");
        }

        snapshot.facts.Sort(StringComparer.Ordinal);
        return snapshot;
    }

    /// <summary>Whether <paramref name="rewritten"/>, a tagged copy of this file, kept everything.</summary>
    public bool IsKeptBy(TagSnapshot rewritten) => Differences(rewritten).Count == 0;

    /// <summary>The facts one of the two has and the other has not. An MP3 that had no ID3v2 tag may gain one.</summary>
    internal IReadOnlyList<string> Differences(TagSnapshot rewritten)
    {
        var left = new List<string>(facts);
        var extra = new List<string>();
        foreach (string fact in rewritten.facts)
        {
            if (!left.Remove(fact) && !MayBeNew(fact))
            {
                extra.Add("+ " + fact);
            }
        }

        return [.. left.Select(fact => "- " + fact), .. extra];
    }

    /// <summary>Whether a fact the original does not have is one the new ID3v2 tag of an MP3 may bring: the tag itself, and, from the file's
    /// ID3v1 tag, the fields that one has room for.</summary>
    private bool MayBeNew(string fact)
    {
        if (facts.Any(had => had.StartsWith(Id3VersionFact, StringComparison.Ordinal)))
        {
            return false;
        }

        return fact.StartsWith(Id3VersionFact, StringComparison.Ordinal)
            || (facts.Contains(Id3v1Fact) && Id3v1Frames.Any(id => fact.StartsWith($"frame|{id}|", StringComparison.Ordinal)));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>The hash of the next <paramref name="count"/> bytes, read in pieces.</summary>
    private static string Hash(Stream file, long count)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        while (count > 0)
        {
            int wanted = (int)Math.Min(buffer.Length, count);
            file.ReadExactly(buffer, 0, wanted);
            hash.AppendData(buffer, 0, wanted);
            count -= wanted;
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static byte[] Read(Stream file, long count)
    {
        if (count < 0 || count > LargestBlock || count > file.Length - file.Position)
        {
            throw new InvalidDataException("A block of the file is longer than the file.");
        }

        byte[] bytes = new byte[count];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static string Latin1(ReadOnlySpan<byte> bytes) => Encoding.Latin1.GetString(bytes);
}

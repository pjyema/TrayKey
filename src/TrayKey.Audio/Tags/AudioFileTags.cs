// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TagLib;
using TagLib.Id3v2;
using TagLib.Mpeg4;
using TagLib.Ogg;

namespace TrayKey.Audio.Tags;

/// <summary>The one place that reads and changes key and BPM tags through TagLib#. The fields are the ones DJ software reads: MP3 <c>TKEY</c>
/// and <c>TBPM</c>; FLAC, Ogg and Opus <c>INITIALKEY</c> and <c>BPM</c>; M4A the <c>initialkey</c> freeform atom and <c>tmpo</c>.
/// <see cref="Apply"/> rewrites the file it is given in place, so only <see cref="TagWriter"/> calls it, and only on a copy.</summary>
public static class AudioFileTags
{
    private const string VorbisKey = "INITIALKEY";
    private const string VorbisBpm = "BPM";
    private const string AppleMean = "com.apple.iTunes";

    // The atom's name is case-sensitive, and programs differ in how they write it: whichever is there is the one read and replaced.
    private static readonly string[] AppleKeyNames = ["initialkey", "INITIALKEY", "InitialKey", "Initialkey", "initialKey"];

    /// <summary>The kind of file <paramref name="path"/> names, or <c>null</c> for one whose tags are not written.</summary>
    public static AudioTagFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp3" => AudioTagFormat.Mp3,
        ".flac" => AudioTagFormat.Flac,
        ".ogg" => AudioTagFormat.OggVorbis,
        ".opus" => AudioTagFormat.Opus,
        ".m4a" => AudioTagFormat.M4a,
        _ => null,
    };

    /// <summary>The key and BPM the file is tagged with, for showing: <c>null</c> when its tags cannot be read. Never changes the file.
    /// </summary>
    public static TagValues? Read(string path)
    {
        try
        {
            return FormatOf(path) is { } format ? ReadExact(path, format) : ReadAnyKind(path);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A damaged file makes the library throw all sorts of things; none of them may stop a list of files.
            return null;
        }
    }

    /// <summary>The tags of a file of a kind that is written, from exactly the fields that would be written. Throws for a file that cannot
    /// be read, so that it is never taken for one with no tags.</summary>
    internal static TagValues ReadExact(string path, AudioTagFormat format)
    {
        using TagLib.File file = Open(path, format);
        switch (format)
        {
            case AudioTagFormat.Mp3:
                var id3 = (TagLib.Id3v2.Tag?)file.GetTag(TagTypes.Id3v2, false);
                return TagValues.Of(Text(id3, "TKEY"), Text(id3, "TBPM"));

            case AudioTagFormat.M4a:
                var apple = (AppleTag?)file.GetTag(TagTypes.Apple, false);
                string? key = apple is null ? null : AppleKeyNames.Select(name => apple.GetDashBox(AppleMean, name)).FirstOrDefault(HasText);
                uint bpm = apple?.BeatsPerMinute ?? 0;
                return TagValues.Of(key, bpm == 0 ? null : bpm.ToString(CultureInfo.InvariantCulture));

            default:
                var xiph = (XiphComment?)file.GetTag(TagTypes.Xiph, false);
                return TagValues.Of(xiph?.GetFirstField(VorbisKey), xiph?.GetFirstField(VorbisBpm));
        }
    }

    /// <summary>Writes the values that are not <c>null</c> into the file and saves it.</summary>
    internal static void Apply(string path, AudioTagFormat format, TagValues changes)
    {
        using TagLib.File file = Open(path, format);
        if (file.PossiblyCorrupt)
        {
            throw new InvalidDataException("The file's tags are damaged.");
        }

        switch (format)
        {
            case AudioTagFormat.Mp3:
                ApplyId3(file, changes);
                break;

            case AudioTagFormat.M4a:
                var apple = (AppleTag)file.GetTag(TagTypes.Apple, true);
                if (changes.Key is { } key)
                {
                    string name = AppleKeyNames.FirstOrDefault(candidate => HasText(apple.GetDashBox(AppleMean, candidate))) ?? AppleKeyNames[0];
                    apple.SetDashBox(AppleMean, name, key);
                }

                if (changes.Bpm is { } bpm)
                {
                    apple.BeatsPerMinute = uint.Parse(bpm, CultureInfo.InvariantCulture);
                }

                break;

            default:
                var xiph = (XiphComment)file.GetTag(TagTypes.Xiph, true);
                if (changes.Key is { } vorbisKey)
                {
                    xiph.SetField(VorbisKey, vorbisKey);
                }

                if (changes.Bpm is { } vorbisBpm)
                {
                    xiph.SetField(VorbisBpm, vorbisBpm);
                }

                break;
        }

        file.Save();
    }

    private static void ApplyId3(TagLib.File file, TagValues changes)
    {
        // The library makes both ID3 tags in memory for any MP3 and saves what it holds: an ID3v1 tag the file did not have is taken out again.
        // The ID3v2 tag it makes for a file with only an ID3v1 one is given that one's fields, which keeps them in front of programs that
        // look no further than ID3v2.
        if ((file.TagTypesOnDisk & TagTypes.Id3v1) == 0)
        {
            file.RemoveTags(TagTypes.Id3v1);
        }

        var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagTypes.Id3v2, true);
        if ((file.TagTypesOnDisk & TagTypes.Id3v2) == 0)
        {
            id3.Version = 3;       // read by every DJ program; a tag that is there keeps its version
        }

        Set("TKEY", changes.Key);
        Set("TBPM", changes.Bpm);

        void Set(string frame, string? value)
        {
            if (value is null)
            {
                return;
            }

            id3.RemoveFrames(frame);
            id3.AddFrame(new TextInformationFrame(frame, StringType.Latin1) { Text = [value] });
        }
    }

    private static TagLib.File Open(string path, AudioTagFormat format)
    {
        string kind = format switch
        {
            AudioTagFormat.Mp3 => "mp3",
            AudioTagFormat.Flac => "flac",
            AudioTagFormat.OggVorbis => "ogg",
            AudioTagFormat.Opus => "opus",
            AudioTagFormat.M4a => "m4a",
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
        };

        // The kind is told, not read off the name: the file written to is a copy under a temporary name.
        return TagLib.File.Create(path, "taglib/" + kind, ReadStyle.Average);
    }

    private static TagValues ReadAnyKind(string path)
    {
        using TagLib.File file = TagLib.File.Create(path);
        uint bpm = file.Tag.BeatsPerMinute;
        return TagValues.Of(file.Tag.InitialKey, bpm == 0 ? null : bpm.ToString(CultureInfo.InvariantCulture));
    }

    private static string? Text(TagLib.Id3v2.Tag? id3, string frame) =>
        id3 is null ? null : TextInformationFrame.Get(id3, frame, false)?.Text.FirstOrDefault(HasText);

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);
}

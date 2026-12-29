// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TagLib;
using TrayKey.Audio;
using TrayKey.Audio.Tags;
using File = System.IO.File;

namespace TrayKey.Tests;

/// <summary>Writing key and BPM tags into files these tests make in a folder of their own: what is written can be read, everything else stays,
/// and whatever goes wrong the original is byte for byte what it was.</summary>
public sealed class TagWriterTests : IDisposable
{
    private static readonly TagValues Wanted = new("8A", "128");

    private readonly string directory = Directory.CreateTempSubdirectory("traykey-tags-").FullName;

    public void Dispose()
    {
        foreach (string path in Directory.EnumerateFiles(directory))
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }

        Directory.Delete(directory, recursive: true);
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("flac")]
    [InlineData("ogg")]
    [InlineData("opus")]
    [InlineData("m4a")]
    public void Write_PutsKeyAndBpmIn_AndChangesNeitherTheSoundNorAnyOtherTag(string kind)
    {
        string path = Tagged(kind);
        float[] sound = Decode(path);
        Dictionary<string, string> tags = OtherTags(path);
        Assert.Equal(TagValues.None, AudioFileTags.Read(path));

        TagWriteResult result = TagWriter.Write(path, Wanted, replaceExisting: false);

        Assert.Equal(TagWriteOutcome.Written, result.Outcome);
        Assert.Equal(Wanted, result.Tags);
        Assert.Equal(Wanted, AudioFileTags.Read(path));
        Assert.Equal(sound, Decode(path));
        Assert.Equal(tags, OtherTags(path));
        AssertNothingLeftBeside(path);
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("flac")]
    [InlineData("ogg")]
    [InlineData("opus")]
    [InlineData("m4a")]
    public void Write_KeepsTagsThatAreThere_UnlessReplacing(string kind)
    {
        string path = Tagged(kind);
        Assert.Equal(TagWriteOutcome.Written, TagWriter.Write(path, new TagValues("Em", null), replaceExisting: false).Outcome);

        // A key and no BPM: the key stays, the BPM is filled in.
        TagWriteResult filled = TagWriter.Write(path, Wanted, replaceExisting: false);

        Assert.Equal(TagWriteOutcome.Written, filled.Outcome);
        Assert.Equal(new TagValues("Em", "128"), AudioFileTags.Read(path));

        // Both there: the file is not touched at all.
        byte[] before = File.ReadAllBytes(path);
        DateTime stamp = File.GetLastWriteTimeUtc(path);
        Assert.Equal(TagWriteOutcome.Unchanged, TagWriter.Write(path, new TagValues("1B", "90"), replaceExisting: false).Outcome);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));

        Assert.Equal(TagWriteOutcome.Written, TagWriter.Write(path, new TagValues("1B", "90"), replaceExisting: true).Outcome);
        Assert.Equal(new TagValues("1B", "90"), AudioFileTags.Read(path));

        // Nothing detected never removes a tag.
        Assert.Equal(TagWriteOutcome.Unchanged, TagWriter.Write(path, TagValues.None, replaceExisting: true).Outcome);
        Assert.Equal(new TagValues("1B", "90"), AudioFileTags.Read(path));
    }

    [Fact]
    public void Write_Mp3_KeepsEveryOtherFrameByteForByte_AndTheTagAtTheEnd()
    {
        (string Id, byte[] Body)[] frames =
        [
            ("TIT2", TagTestFiles.Text("Title")),
            ("COMM", [0, .. "eng"u8, .. "iTunNORM"u8, 0, .. " 0000A1"u8]),
            ("POPM", [.. "rating@example.test"u8, 0, 196, 0, 0, 1, 7]),
            ("APIC", [0, .. "image/png"u8, 0, 3, 0, .. TagTestFiles.Picture]),
            ("GEOB", [0, .. "application/octet-stream"u8, 0, 0, .. "Serato Markers_"u8, 0, .. TagTestFiles.Noise(300, 9)]),
            ("PRIV", [.. "TRAKTOR4"u8, 0, .. TagTestFiles.Noise(200, 11)]),
            ("ZZZZ", TagTestFiles.Noise(40, 13)),
        ];
        byte[] end = [.. "TAG"u8, .. "Old Title"u8.ToArray(), .. new byte[116]];
        string path = TagTestFiles.Mp3(directory, leading: TagTestFiles.Id3(frames), trailing: end);

        Assert.Equal(TagWriteOutcome.Written, TagWriter.Write(path, Wanted, replaceExisting: false).Outcome);

        byte[] written = File.ReadAllBytes(path);
        Assert.Equal(3, written[3]);       // still ID3v2.3
        Assert.Equal(end, written[^end.Length..]);
        foreach ((string id, byte[] body) in frames.Where(frame => frame.Id is not ("TIT2" or "POPM")))
        {
            Assert.True(written.AsSpan().IndexOf(body) >= 0, $"{id} was not kept");
        }

        using var file = TagLib.File.Create(path);
        var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagTypes.Id3v2);
        Assert.Equal("Title", id3.Title);
        TagLib.Id3v2.PopularimeterFrame rating = TagLib.Id3v2.PopularimeterFrame.Get(id3, "rating@example.test", create: false);
        Assert.Equal((196, 263UL), ((int)rating.Rating, rating.PlayCount));
    }

    [Fact]
    public void Write_Flac_KeepsPictureApplicationBlockAndComments()
    {
        string path = TagTestFiles.Flac(directory, "tone.flac", "TITLE=Title", "Serato_Markers=abc", "REPLAYGAIN_TRACK_GAIN=-6.00 dB");

        Assert.Equal(TagWriteOutcome.Written, TagWriter.Write(path, Wanted, replaceExisting: false).Outcome);

        byte[] written = File.ReadAllBytes(path);
        Assert.True(written.AsSpan().IndexOf(TagTestFiles.Picture) >= 0);
        Assert.True(written.AsSpan().IndexOf(TagTestFiles.Noise(64, 5)) >= 0);
        Assert.True(written.AsSpan().IndexOf("-6.00 dB"u8) >= 0);
        Assert.True(written.AsSpan().IndexOf("abc"u8) >= 0);
    }

    [Theory]
    [InlineData("wav")]
    [InlineData("aac")]
    [InlineData("mp4")]
    [InlineData("wma")]
    public void Write_LeavesOtherKindsAlone(string extension)
    {
        string path = TagTestFiles.Wave(directory, "tone." + extension);
        byte[] before = File.ReadAllBytes(path);

        Assert.Equal(TagWriteOutcome.NotWritable, TagWriter.Write(path, Wanted, replaceExisting: true).Outcome);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("flac")]
    [InlineData("ogg")]
    [InlineData("opus")]
    [InlineData("m4a")]
    public void Write_ThatFails_LeavesTheOriginalByteForByte(string kind)
    {
        string path = Tagged(kind);
        byte[] before = File.ReadAllBytes(path);

        (Action<string> Fault, TagWriteOutcome Outcome)[] faults =
        [
            (_ => throw new IOException("full", unchecked((int)0x80070070)), TagWriteOutcome.DiskFull),
            (_ => throw new InvalidOperationException("broken"), TagWriteOutcome.Failed),

            // A copy that lost or changed something is thrown away: its sound, its length, another tag.
            (copy => Damage(copy, bytes => bytes[bytes.Length / 2] ^= 0x55), TagWriteOutcome.NotSafe),
            (copy => File.WriteAllBytes(copy, File.ReadAllBytes(copy)[..^300]), TagWriteOutcome.NotSafe),
            (RemoveTitle, TagWriteOutcome.NotSafe),
        ];
        foreach ((Action<string> fault, TagWriteOutcome outcome) in faults)
        {
            TagWriteResult result = TagWriter.Write(path, Wanted, replaceExisting: true, fault);

            // A cut or damaged copy may also be refused as unreadable rather than as different.
            Assert.True(result.Outcome == outcome || (outcome == TagWriteOutcome.NotSafe && result.Outcome == TagWriteOutcome.Unsupported),
                $"expected {outcome}, was {result.Outcome}");
            Assert.Equal(before, File.ReadAllBytes(path));
            AssertNothingLeftBeside(path);
        }
    }

    [Fact]
    public void Write_SkipsAReadOnlyFile()
    {
        string path = Tagged("flac");
        byte[] before = File.ReadAllBytes(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        Assert.Equal(TagWriteOutcome.ReadOnly, TagWriter.Write(path, Wanted, replaceExisting: true).Outcome);
        Assert.Equal(before, File.ReadAllBytes(path));
        AssertNothingLeftBeside(path);
    }

    [Theory]
    [InlineData(FileShare.None)]
    [InlineData(FileShare.ReadWrite | FileShare.Delete)]
    public void Write_SkipsAFileAnotherProgramHasOpen(FileShare share)
    {
        string path = Tagged("flac");
        byte[] before = File.ReadAllBytes(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, share))
        {
            Assert.Equal(TagWriteOutcome.InUse, TagWriter.Write(path, Wanted, replaceExisting: true).Outcome);
        }

        Assert.Equal(before, File.ReadAllBytes(path));
        AssertNothingLeftBeside(path);
    }

    [Theory]
    [InlineData("mp3")]
    [InlineData("flac")]
    [InlineData("ogg")]
    [InlineData("opus")]
    [InlineData("m4a")]
    public void Write_RefusesAFileThatIsNotWhatItsNameSays(string kind)
    {
        string path = Path.Combine(directory, "noise." + kind);
        File.WriteAllBytes(path, TagTestFiles.Noise(5000, 17));
        byte[] before = File.ReadAllBytes(path);

        TagWriteResult result = TagWriter.Write(path, Wanted, replaceExisting: true);

        Assert.NotEqual(TagWriteOutcome.Written, result.Outcome);
        Assert.Equal(before, File.ReadAllBytes(path));
        AssertNothingLeftBeside(path);
    }

    private static float[] Decode(string path) =>
        AudioFileMonoSource.ReadAll(path, 22050, cancellation: TestContext.Current.CancellationToken);

    private static void Damage(string path, Action<byte[]> damage)
    {
        byte[] bytes = File.ReadAllBytes(path);
        damage(bytes);
        File.WriteAllBytes(path, bytes);
    }

    private static void RemoveTitle(string copy)
    {
        using var file = TagLib.File.Create(copy, "taglib/" + SniffedKind(copy), ReadStyle.Average);
        file.Tag.Title = null;
        file.Save();
    }

    private static string SniffedKind(string path)
    {
        byte[] head = File.ReadAllBytes(path)[..64];
        return head.AsSpan().StartsWith("ID3"u8) ? "mp3"
            : head.AsSpan().StartsWith("fLaC"u8) ? "flac"
            : head.AsSpan(4).StartsWith("ftyp"u8) ? "m4a"
            : head.AsSpan().IndexOf("OpusHead"u8) >= 0 ? "opus" : "ogg";
    }

    /// <summary>Every tag but key and BPM, as the library reads them.</summary>
    private static Dictionary<string, string> OtherTags(string path)
    {
        using var file = TagLib.File.Create(path);
        Tag tag = file.Tag;
        return new Dictionary<string, string>
        {
            ["title"] = tag.Title ?? string.Empty,
            ["performers"] = string.Join('|', tag.Performers),
            ["album"] = tag.Album ?? string.Empty,
            ["comment"] = tag.Comment ?? string.Empty,
            ["pictures"] = string.Join('|', tag.Pictures.Select(picture => Convert.ToHexString(picture.Data.Data))),
        };
    }

    private static void AssertNothingLeftBeside(string path) =>
        Assert.Equal([Path.GetFileName(path)], Directory.EnumerateFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));

    /// <summary>A file of <paramref name="kind"/> with a title, an artist, an album, a comment and a picture, and no key or BPM.</summary>
    private string Tagged(string kind)
    {
        string path = kind switch
        {
            "mp3" => TagTestFiles.Mp3(directory, leading: TagTestFiles.Id3(("TIT2", TagTestFiles.Text("Title")))),
            "flac" => TagTestFiles.Flac(directory),
            "ogg" => TagTestFiles.Vorbis(directory),
            "opus" => TagTestFiles.Opus(directory),
            _ => TagTestFiles.M4a(directory),
        };
        using (var file = TagLib.File.Create(path))
        {
            file.Tag.Title = "Title";
            file.Tag.Performers = ["Artist"];
            file.Tag.Album = "Album";
            file.Tag.Comment = "A comment";
            file.Tag.Pictures = [new Picture(new ByteVector(TagTestFiles.Picture)) { Type = PictureType.FrontCover, MimeType = "image/png" }];
            file.Save();
        }

        return path;
    }
}

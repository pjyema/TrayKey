// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public class ReferenceManifestTests
{
    private static readonly string Base = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "chords"));

    [Fact]
    public void ALine_IsTheAudioAndItsReference_RelativePathsFromTheManifestsFolder()
    {
        IReadOnlyList<ReferenceEntry> entries = ReferenceManifest.Parse(["songs/a.flac | labels/a.lab", "# skipped", string.Empty], Base);

        ReferenceEntry entry = Assert.Single(entries);
        Assert.Equal(Path.GetFullPath(Path.Combine(Base, "songs", "a.flac")), entry.AudioPath);
        Assert.Equal(Path.GetFullPath(Path.Combine(Base, "labels", "a.lab")), entry.ReferencePath);
    }

    [Fact]
    public void AnAbsolutePath_IsKept_AndQuotesAreDropped()
    {
        string audio = Path.Combine(Path.GetTempPath(), "x", "b.wav");

        ReferenceEntry entry = Assert.Single(ReferenceManifest.Parse([$"\"{audio}\" | b.lab"], Base));

        Assert.Equal(Path.GetFullPath(audio), entry.AudioPath);
        Assert.Equal(Path.GetFullPath(Path.Combine(Base, "b.lab")), entry.ReferencePath);
    }

    [Theory]
    [InlineData("only-one-field")]
    [InlineData("a | b | c")]
    [InlineData(" | b.lab")]
    [InlineData("a.wav | ")]
    public void ABadLine_IsRefused_WithItsLineNumber(string line)
    {
        FormatException error = Assert.Throws<FormatException>(() => ReferenceManifest.Parse(["a.wav | a.lab", line], Base));

        Assert.Contains("line 2", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("|")]
    [InlineData("	")]
    [InlineData(";")]
    public void EachSeparator_ReadsTheSameLine(string separator)
    {
        ReferenceEntry entry = Assert.Single(ReferenceManifest.Parse([$"songs/a.flac {separator} labels/a.lab"], Base));

        Assert.Equal(Path.GetFullPath(Path.Combine(Base, "songs", "a.flac")), entry.AudioPath);
        Assert.Equal(Path.GetFullPath(Path.Combine(Base, "labels", "a.lab")), entry.ReferencePath);
    }

    [Fact]
    public void Lines_SkipBlankAndCommentLines_AndKeepTheirOwnNumbers()
    {
        ManifestLine[] lines = [.. ReferenceManifest.Lines(["# header", string.Empty, "  a.wav | C  ", "b.wav	Am	128"])];

        Assert.Equal([3, 4], lines.Select(line => line.Number));
        Assert.Equal(["a.wav", "C"], lines[0].Fields);
        Assert.Equal("a.wav | C", lines[0].Text);
        Assert.Equal(["b.wav", "Am", "128"], lines[1].Fields);
    }

    [Fact]
    public void ResolvePath_TakesARelativePathFromTheFolder_AndDropsQuotes()
    {
        Assert.Equal(Path.GetFullPath(Path.Combine(Base, "x", "a.wav")), ReferenceManifest.ResolvePath("\"x/a.wav\"", Base));
    }
}

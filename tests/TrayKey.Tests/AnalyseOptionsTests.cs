// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli;

namespace TrayKey.Tests;

/// <summary>The flags of the whole-song modes: <c>--analyse</c> (with <c>--json</c>) and the research mode <c>--sections-eval</c> (with
/// <c>--splices</c>), and the command lines that cannot be used.</summary>
public class AnalyseOptionsTests
{
    private static CommandLineOptions? Parse(params string[] args)
    {
        TextWriter before = Console.Error;
        Console.SetError(TextWriter.Null);      // the refusals are said on the error stream; the tests read the answer
        try
        {
            return CommandLineOptions.Parse(args);
        }
        finally
        {
            Console.SetError(before);
        }
    }

    [Fact]
    public void Analyse_NamesTheFile_AndWritesNoJsonUnlessAsked()
    {
        CommandLineOptions options = Parse("--analyse", "song.flac")!;

        Assert.Equal("song.flac", options.AnalysePath);
        Assert.False(options.Json);
        Assert.True(Parse("--analyse", "song.flac", "--json")!.Json);
    }

    [Fact]
    public void Json_BelongsToAnalyse() => Assert.Null(Parse("--json"));

    [Fact]
    public void Analyse_IsAWholeFileMode_ItCannotBeCombinedWithTheOtherSources()
    {
        Assert.Null(Parse("--analyse", "a.wav", "--file", "b.wav"));
        Assert.Null(Parse("--analyse", "a.wav", "--eval", "folder"));
        Assert.Null(Parse("--analyse", "a.wav", "--mic"));
        Assert.Null(Parse("--analyse", "a.wav", "--beats"));
        Assert.Null(Parse("--analyse", "a.wav", "--sections-eval", "m.txt"));
    }

    [Fact]
    public void SectionsEval_ReadsAManifest_AndSplicesBelongToIt()
    {
        CommandLineOptions options = Parse("--sections-eval", "manifest.txt", "--splices", "50")!;

        Assert.Equal("manifest.txt", options.SectionsEvalPath);
        Assert.Equal(50, options.Splices);
        Assert.Equal(0, Parse("--sections-eval", "manifest.txt")!.Splices);
        Assert.Null(Parse("--splices", "50"));
        Assert.Null(Parse("--sections-eval", "manifest.txt", "--splices", "-1"));
    }

    [Fact]
    public void SectionsEval_ReplaysEachTrackAsASessionPlaysIt_SoItTakesNoSessionFlagAndNoOtherSource()
    {
        Assert.Null(Parse("--sections-eval", "manifest.txt", "--eval", "folder"));
        Assert.Null(Parse("--sections-eval", "manifest.txt", "--file", "a.wav"));
        Assert.NotNull(Parse("--sections-eval", "manifest.txt", "--jobs", "4", "--cache", "cache"));
    }
}

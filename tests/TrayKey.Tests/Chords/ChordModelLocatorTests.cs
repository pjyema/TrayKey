// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>Finding the chord models: files beside the key's, each checked against its pin and read once. It is optional like madmom's key
/// network, so its absence is a state to report and not an error.</summary>
public class ChordModelLocatorTests
{
    private static readonly string[] FileNames = ["traykey-chords.onnx", "traykey-chords-crf.json"];

    private static readonly string[] MadmomFileNames = ["madmom-chords-frontend.onnx", "madmom-chords.onnx", "madmom-chords-crf.json"];

    private static DirectoryInfo Folder(params string[] files)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("traykey-chord-models-");
        foreach (string file in files)
        {
            File.WriteAllText(Path.Combine(folder.FullName, file), "x");
        }

        return folder;
    }

    [Fact]
    public void TheFileNames_AreTheOnesTheExportWrites_AndEachIsPinned()
    {
        Assert.Equal(FileNames, new[] { ModelLocator.ChordNetworkFileName, ModelLocator.ChordCrfFileName });
        Assert.Equal(
            MadmomFileNames,
            new[] { ModelLocator.MadmomChordFrontEndFileName, ModelLocator.MadmomChordNetworkFileName, ModelLocator.MadmomChordCrfFileName });
        Assert.All(FileNames.Concat(MadmomFileNames), name => Assert.Contains(name, KnownModels.Hashes.Keys));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void WithAFileMissing_ThereIsNoChordModel_AndTheReasonSaysWhichAndWhatToRun(int missing)
    {
        DirectoryInfo folder = Folder([.. FileNames.Where((_, index) => index != missing)]);
        try
        {
            Assert.False(ModelLocator.TryReadChordModel(folder.FullName, out ChordModelData? model, out string reason));

            Assert.Null(model);
            Assert.Contains(FileNames[missing], reason, StringComparison.Ordinal);
            Assert.Contains("fetch-models.ps1", reason, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void FilesThatAreNotThePinnedOnes_AreAnUnexpectedFile_NotAModel()
    {
        DirectoryInfo folder = Folder(FileNames);
        try
        {
            Assert.False(ModelLocator.TryReadChordModel(folder.FullName, out ChordModelData? model, out string reason));

            Assert.Null(model);
            Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void WithNoModelsFolder_ThereIsNoChordModel_AndTheReasonSaysWhatToRun()
    {
        Assert.False(ModelLocator.TryReadChordModel(directory: null, out _, out string reason));
        Assert.Contains("fetch-models.ps1", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRealFiles_AreReadOnce_IntoTheBytesTheDetectorOpens_AndAParsedCrf()
    {
        Assert.SkipWhen(!ModelLocator.TryReadChordModel(out ChordModelData? model, out string reason), reason);

        Assert.NotEmpty(model!.Network);
        Assert.Equal(ChordClasses.Count, model.Crf.Start.Length);
    }

    [Fact]
    public void WithoutMadmomsFiles_ThereIsNothingToCompareWith_AndTheReasonSaysWhichIsMissing()
    {
        DirectoryInfo folder = Folder(FileNames);
        try
        {
            Assert.False(ModelLocator.TryReadMadmomChordModel(folder.FullName, out MadmomChordModelData? model, out string reason));

            Assert.Null(model);
            Assert.Contains(MadmomFileNames[0], reason, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

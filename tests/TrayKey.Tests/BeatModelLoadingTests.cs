// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>How a beat model is read, or refused with a reason: the one way the tray, the self-test, the pulse tool and the harness all do
/// it.</summary>
public sealed class BeatModelLoadingTests : IDisposable
{
    private readonly string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"kft-beatmodel-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string File(string text)
    {
        string path = Path.Combine(folder, "madmom-beats.json");
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    [Theory]
    [InlineData("{\"format\": \"one\"}")]
    [InlineData("{\"format\": 1, \"dbn\": 5}")]
    public void TextWithTheWrongKindOfValue_IsRefused_WithAReason_NotThrown(string json)
    {
        Assert.False(BeatModel.TryParse(json, out BeatModel? model, out string reason));

        Assert.Null(model);
        Assert.NotEmpty(reason);
    }

    [Fact]
    public void AFileThatIsNotThere_IsRefused_WithAReason()
    {
        Assert.False(BeatModel.TryLoad(Path.Combine(folder, "missing.json"), out BeatModel? model, out string reason));

        Assert.Null(model);
        Assert.Contains("FileNotFoundException", reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("this is not json")]
    [InlineData("{\"format\": 2}")]
    [InlineData("{\"format\": 1}")]
    public void AFileThatIsNotAModel_IsRefused_WithAReason(string text)
    {
        Assert.False(BeatModel.TryLoad(File(text), out BeatModel? model, out string reason));

        Assert.Null(model);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("this is not json")]
    [InlineData("{\"format\": 2}")]
    [InlineData("{\"format\": 1}")]
    public void TextThatIsNotAModel_IsRefused_WithAReason(string text)
    {
        Assert.False(BeatModel.TryParse(text, out BeatModel? model, out string reason));

        Assert.Null(model);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void TheRealModelsText_IsReadOnceAndGivesTheSameModelAsTheFile()
    {
        Assert.SkipWhen(!ModelLocator.TryReadBeatModel(out string json, out _), "The beat model is not fetched on this machine.");

        Assert.True(BeatModel.TryParse(json, out BeatModel? fromText, out string reason), reason);
        Assert.True(BeatModel.TryLoad(ModelLocator.TryFindBeatModel(out _)!, out BeatModel? fromFile, out reason), reason);
        Assert.Equal(fromFile!.Networks.Count, fromText!.Networks.Count);
        Assert.Equal(fromFile.Bands.Count, fromText.Bands.Count);
    }

    [Fact]
    public void TheRealModel_IsRead()
    {
        string? path = ModelLocator.TryFindBeatModel(out _);
        Assert.SkipWhen(path is null, "The beat model is not fetched on this machine.");

        Assert.True(BeatModel.TryLoad(path!, out BeatModel? model, out string reason), reason);
        Assert.NotNull(model);
        Assert.Equal(string.Empty, reason);
    }
}

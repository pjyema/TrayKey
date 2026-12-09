// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>How the app knows setup left the song analyser out: the three chord model files are not all in the models folder. A look at the
/// folder, so it does not need the real models and is true or false whatever <c>models/</c> holds.</summary>
public sealed class ChordModelPresenceTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "kft-chordfiles-" + Guid.NewGuid().ToString("N"));

    public ChordModelPresenceTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void ThreeFilesArePresent_AnyOneMissingIsAbsent_AndNoFolderIsAbsent()
    {
        string[] names = [ModelLocator.ChordFrontEndFileName, ModelLocator.ChordNetworkFileName, ModelLocator.ChordCrfFileName];

        Assert.False(ModelLocator.HasChordModelFiles(null));
        Assert.False(ModelLocator.HasChordModelFiles(folder));
        foreach (string name in names)
        {
            File.WriteAllBytes(Path.Combine(folder, name), [0]);
            Assert.Equal(name == names[^1], ModelLocator.HasChordModelFiles(folder));
        }

        File.Delete(Path.Combine(folder, names[1]));
        Assert.False(ModelLocator.HasChordModelFiles(folder));
    }

    [Fact]
    public void WithoutTheFiles_ReadingTheModelFailsWithAReason_NotAnException()
    {
        Assert.False(ModelLocator.TryReadChordModel(folder, out ChordModelData? model, out string reason));
        Assert.Null(model);
        Assert.Contains(ModelLocator.ChordFrontEndFileName, reason, StringComparison.Ordinal);
    }
}

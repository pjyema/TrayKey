// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>What the command line asks for: one path and nothing else is a file to open, and a path is acceptable only if it names a song the
/// app decodes.</summary>
public sealed class FileOpenRequestTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "kft-open-" + Guid.NewGuid().ToString("N"));

    public FileOpenRequestTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string File(string name)
    {
        string path = Path.Combine(folder, name);
        System.IO.File.WriteAllBytes(path, [0]);
        return path;
    }

    [Fact]
    public void OneArgumentThatIsNotAFlag_IsAPathToOpen()
    {
        Assert.True(FileOpenRequest.TryParse([@"C:\music\Strobe.flac"], out string? path));
        Assert.Equal(@"C:\music\Strobe.flac", path);
    }

    [Theory]
    [InlineData("--self-test")]
    [InlineData("--after-crash")]
    [InlineData("--snapshots")]
    [InlineData("")]
    [InlineData("   ")]
    public void AFlagOrNothing_IsNotAPath(string argument)
    {
        Assert.False(FileOpenRequest.TryParse([argument], out string? path));
        Assert.Null(path);
    }

    [Fact]
    public void NoArguments_AreNotAPath()
    {
        Assert.False(FileOpenRequest.TryParse([], out _));
    }

    [Fact]
    public void TwoArguments_AreNotOnePath()
    {
        Assert.False(FileOpenRequest.TryParse([@"C:\music\a.flac", @"C:\music\b.flac"], out _));
    }

    [Fact]
    public void ASongThatIsThere_IsAcceptable()
    {
        Assert.True(FileOpenRequest.IsAcceptable(File("Strobe.wav")));
    }

    [Fact]
    public void AMissingFile_ARelativePath_AndAKindTheAppDoesNotDecode_AreRefused()
    {
        Assert.False(FileOpenRequest.IsAcceptable(Path.Combine(folder, "missing.wav")));
        Assert.False(FileOpenRequest.IsAcceptable("Strobe.wav"));
        Assert.False(FileOpenRequest.IsAcceptable(File("notes.txt")));
    }
}

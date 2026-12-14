// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The folder updates go into: what stays after a failed update, and what never does.</summary>
public sealed class UpdateFolderTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-update-folder-");

    private string Root => Path.Combine(directory.FullName, "updates");

    public void Dispose() => directory.Delete(recursive: true);

    private string Make(params string[] relative)
    {
        foreach (string path in relative)
        {
            string full = Path.Combine(Root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "x");
        }

        return Root;
    }

    [Fact]
    public void TheFolderIsTheAppsOwn_UnderItsLocalData()
    {
        Assert.Equal(Path.Combine("data", "TrayKey", "updates"), UpdateFolder.Root("data"));
        Assert.Equal(Path.Combine("root", "1.5.0"), UpdateFolder.For("root", "1.5.0"));
        Assert.Equal(Path.Combine("root", "setup.log"), UpdateFolder.LogPath("root"));
    }

    [Fact]
    public void Clear_RemovesEveryVersionsFolderAndTheFolderItself()
    {
        Make(@"1.5.0\TrayKey-1.5.0-setup.exe", @"1.6.0\TrayKey-1.6.0-setup.exe.partial", "setup.log");

        UpdateFolder.Clear(Root, keepSetupLog: false);

        Assert.False(Directory.Exists(Root));
    }

    [Fact]
    public void Clear_CanSpareSetupsLog_ForAnUpdateThatDidNotInstall()
    {
        Make(@"1.5.0\TrayKey-1.5.0-setup.exe", "setup.log");

        UpdateFolder.Clear(Root, keepSetupLog: true);

        Assert.True(File.Exists(Path.Combine(Root, "setup.log")));
        Assert.False(Directory.Exists(Path.Combine(Root, "1.5.0")));
    }

    [Fact]
    public void Clear_OfAFolderThatIsNotThere_DoesNothing()
    {
        UpdateFolder.Clear(Root, keepSetupLog: false);

        Assert.False(Directory.Exists(Root));
    }

    [Fact]
    public void AFileSetupStillHolds_StaysForTheNextStart_WithoutAnError()
    {
        Make(@"1.5.0\setup.exe", @"1.5.0\other.txt");
        using var held = new FileStream(Path.Combine(Root, "1.5.0", "setup.exe"), FileMode.Open, FileAccess.Read, FileShare.Read);

        UpdateFolder.Clear(Root, keepSetupLog: false);

        Assert.True(File.Exists(Path.Combine(Root, "1.5.0", "setup.exe")));
        Assert.False(File.Exists(Path.Combine(Root, "1.5.0", "other.txt")));
    }

    [Fact]
    public void Delete_RemovesOneVersionAndLeavesTheOthers()
    {
        Make(@"1.5.0\a.exe", @"1.6.0\b.exe");

        UpdateFolder.Delete(UpdateFolder.For(Root, "1.5.0"));

        Assert.False(Directory.Exists(Path.Combine(Root, "1.5.0")));
        Assert.True(File.Exists(Path.Combine(Root, "1.6.0", "b.exe")));
    }
}

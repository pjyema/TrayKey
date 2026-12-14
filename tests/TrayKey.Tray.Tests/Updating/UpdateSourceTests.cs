// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The switch that reads updates from a folder: only a beta build knows it, and only in its one exact form.</summary>
public class UpdateSourceTests
{
    [Fact]
    public void ABetaBuild_ReadsTheFolder_AsAFullPath()
    {
        bool read = UpdateSource.TryRead(["--update-from", @"release\next"], beta: true, out string folder);

        Assert.True(read);
        Assert.Equal(Path.GetFullPath(@"release\next"), folder);
    }

    [Fact]
    public void AReleaseBuild_IgnoresTheSwitch()
    {
        bool read = UpdateSource.TryRead(["--update-from", @"C:\release\next"], beta: false, out string folder);

        Assert.False(read);
        Assert.Equal(string.Empty, folder);
    }

    [Theory]
    [InlineData("--update-from")]
    [InlineData("--update-from", "")]
    [InlineData("--update-from", "   ")]
    [InlineData("--update-from", @"C:\one", @"C:\two")]
    [InlineData(@"C:\one", "--update-from")]
    [InlineData(@"C:\songs\a.flac")]
    [InlineData("--self-test")]
    public void AnythingButTheSwitchAndOneFolder_IsNoSource(params string[] args) =>
        Assert.False(UpdateSource.TryRead(args, beta: true, out _));

    [Fact]
    public void ThePathOfASong_IsStillOnlyASong()
    {
        // The switch is two arguments, so a start with one path (Explorer's Open with) is read as before and never as a folder of updates.
        Assert.True(FileOpenRequest.TryParse([@"C:\songs\a.flac"], out _));
        Assert.False(FileOpenRequest.TryParse(["--update-from", @"C:\release\next"], out _));
    }
}

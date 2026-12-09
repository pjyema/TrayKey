// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class StartupRulesTests
{
    // Task Manager's Startup tab records its switch in a 12-byte value: the first byte is 02 or 06 while
    // the entry is enabled and 03 or 07 once it is disabled (the low bit is "disabled").
    [Theory]
    [InlineData(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x07, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[0], false)]
    public void DisabledInTaskManager_IsTheLowBitOfTheFirstByte(byte[] approval, bool expected)
    {
        Assert.Equal(expected, StartupRules.IsDisabledByUser(approval));
    }

    [Fact]
    public void WithNoApprovalValue_TheEntryIsNotDisabled()
    {
        Assert.False(StartupRules.IsDisabledByUser(null));
    }

    [Fact]
    public void TheCommand_IsTheQuotedPath_SoAFolderWithSpacesWorks()
    {
        Assert.Equal("\"C:\\Program Files\\Key Find\\TrayKey.exe\"", StartupRules.CommandFor(@"C:\Program Files\Key Find\TrayKey.exe"));
    }

    [Theory]
    [InlineData("\"C:\\Apps\\TrayKey.exe\"", @"C:\Apps\TrayKey.exe", true)]
    [InlineData("\"c:\\apps\\traykey.EXE\"", @"C:\Apps\TrayKey.exe", true)]      // case does not matter
    [InlineData("\"C:\\Apps\\TrayKey.exe\" --minimised", @"C:\Apps\TrayKey.exe", true)]
    [InlineData("C:\\Apps\\TrayKey.exe", @"C:\Apps\TrayKey.exe", true)]          // unquoted, as older versions wrote it
    [InlineData("\"D:\\Moved\\TrayKey.exe\"", @"C:\Apps\TrayKey.exe", false)]     // the folder was moved
    [InlineData("", @"C:\Apps\TrayKey.exe", false)]
    [InlineData("\"C:\\Apps\\TrayKey.exe", @"C:\Apps\TrayKey.exe", false)]         // an unterminated quote is not a match
    public void TheEntryPointsAtThisCopy_OnlyIfItsPathIsThisOne(string command, string path, bool expected)
    {
        Assert.Equal(expected, StartupRules.PointsAt(command, path));
    }

    [Fact]
    public void AMovedFolder_NeedsItsEntryRewritten_AFreshOneDoesNot_AndNothingIsCreatedFromNothing()
    {
        const string here = @"C:\Apps\TrayKey.exe";

        Assert.True(StartupRules.NeedsRewrite(existingCommand: "\"D:\\Old\\TrayKey.exe\"", disabledByUser: false, here, _ => false));
        Assert.False(StartupRules.NeedsRewrite(existingCommand: "\"C:\\Apps\\TrayKey.exe\"", disabledByUser: false, here, _ => false));
        Assert.False(StartupRules.NeedsRewrite(existingCommand: null, disabledByUser: false, here, _ => false));   // never turned on: leave it off
    }

    [Fact]
    public void AnEntryThePersonSwitchedOffInTaskManager_IsLeftAlone_EvenIfItsPathIsStale()
    {
        Assert.False(StartupRules.NeedsRewrite("\"D:\\Old\\TrayKey.exe\"", disabledByUser: true, @"C:\Apps\TrayKey.exe", _ => false));
    }

    [Fact]
    public void AnEntryNamingAnotherCopyThatStillExists_IsNotTakenOver_ButOneNamingAMissingFileIs()
    {
        const string here = @"C:\Dev\TrayKey.exe";
        const string installed = @"""C:\Apps\Installed\TrayKey.exe""";
        string? asked = null;

        Assert.False(StartupRules.NeedsRewrite(installed, disabledByUser: false, here, path =>
        {
            asked = path;
            return true;
        }));
        Assert.Equal(@"C:\Apps\Installed\TrayKey.exe", asked);
        Assert.True(StartupRules.NeedsRewrite(installed, disabledByUser: false, here, _ => false));
    }
}

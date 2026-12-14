// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The command line Setup is started with: written as Inno Setup documents its switches, and safe for a folder with a space in it.</summary>
public sealed class SetupArgumentsTests
{
    [Fact]
    public void ForAFolderWithASpace_EveryPathIsQuoted_AndTheSwitchesAreInnosOwn()
    {
        string arguments = SetupArguments.For(@"C:\Users\Ana Pérez\AppData\Local\Programs\TrayKey\", @"C:\Users\Ana Pérez\AppData\Local\TrayKey\updates\setup.log");

        Assert.Equal(
            "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /NORESTART /SP- /DIR=\"C:\\Users\\Ana Pérez\\AppData\\Local\\Programs\\TrayKey\" "
            + "/LOG=\"C:\\Users\\Ana Pérez\\AppData\\Local\\TrayKey\\updates\\setup.log\" /UPDATEDBYAPP",
            arguments);
    }

    [Fact]
    public void TheArguments_NameNoTasks_SoSetupKeepsWhatTheEarlierInstallChose()
    {
        string arguments = SetupArguments.For(@"C:\App", @"C:\App\setup.log");

        Assert.DoesNotContain("/TASKS", arguments, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/MERGETASKS", arguments, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/VERYSILENT", arguments, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("/UPDATEDBYAPP", arguments, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\Programs\TrayKey\", "/DIR=\"C:\\Programs\\TrayKey\" ")]
    [InlineData(@"C:\Programs\TrayKey", "/DIR=\"C:\\Programs\\TrayKey\" ")]
    [InlineData(@"C:\", "/DIR=\"C:\\\" ")]
    public void AFolderEndingInABackslash_DoesNotEscapeItsClosingQuote_ExceptADriveRoot(string folder, string expected) =>
        Assert.Contains(expected, SetupArguments.For(folder, @"C:\log.txt"), StringComparison.Ordinal);

    [Theory]
    [InlineData("", @"C:\log.txt")]
    [InlineData("   ", @"C:\log.txt")]
    [InlineData("C:\\a\"b", @"C:\log.txt")]
    [InlineData(@"C:\App", "C:\\a\"b.txt")]
    public void APathThatIsEmptyOrHasAQuote_IsRefused(string folder, string log) =>
        Assert.ThrowsAny<ArgumentException>(() => SetupArguments.For(folder, log));
}

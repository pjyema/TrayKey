// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The one address the tray opens in a browser is a release page of this project; anything else is refused before the shell is asked. (The
/// accepting side is not run here: it would open a browser.)</summary>
public class ReleasePageLauncherTests
{
    [Theory]
    [InlineData("https://evil.example/pjyema/TrayKey/releases/tag/v9.0.0")]
    [InlineData("http://github.com/pjyema/TrayKey/releases")]
    [InlineData("https://github.com/Someone/Other/releases")]
    [InlineData("https://github.com/pjyema/TrayKey/releases?x=1")]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("ms-settings:sound")]
    public void AnAddressThatIsNotAReleasePage_IsNotOpened(string address) =>
        Assert.False(ShellLauncher.TryOpenReleasePage(new Uri(address)));

    [Fact]
    public void NoAddress_IsNotOpened() => Assert.False(ShellLauncher.TryOpenReleasePage(null));
}

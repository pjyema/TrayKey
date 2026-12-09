// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The welcome is built once, so when Windows changes the DPI it is in it has to follow: its own padding, the key's two fonts and the
/// notes' fonts are not scaled by WinForms. A test cannot make Windows change a window's DPI, so it asks the window to follow a factor.</summary>
[Collection(WindowsCollection.Name)]
public class WelcomeDpiTests
{
    private static readonly WelcomeFacts Facts = new(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null);

    private static WelcomeWindow Shown() =>
        OffScreen.Shown(new WelcomeWindow(Facts, new TraySettings(), startWithWindows: false, windowsLanguage: () => UiLanguage.English));

    [Fact]
    public void TheWindowsOwnPadding_IsMadeAgainAtTheDpiItIsAt()
    {
        using WelcomeWindow window = Shown();
        window.Padding = new Padding(1);      // what a window that WinForms did not scale would still hold from the DPI it came from

        window.FollowDpi(1f);

        int Device(int logical) => window.LogicalToDeviceUnits(logical);
        Assert.Equal(new Padding(Device(24), Device(8), Device(24), Device(16)), window.Padding);
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(0.5f)]
    public void TheWindow_CanBeDrawnAfterItsFontsWereReplaced_AndAfterTheyWereReplacedAgain(float factor)
    {
        using WelcomeWindow window = Shown();

        window.FollowDpi(factor);
        window.FollowDpi(1 / factor);

        // A font that was disposed while something still held it throws when it is drawn with.
        using var picture = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
        window.DrawToBitmap(picture, new Rectangle(Point.Empty, window.ClientSize));
    }
}

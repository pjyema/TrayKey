// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The windows that stay open while the person changes Windows' light or dark (or high contrast) must follow it. Windows
/// says so on a thread of its own, so the change has to be marshalled to the window's thread: the tests do it the same way.
/// </summary>
[Collection(WindowsCollection.Name)]
public class ThemeFollowingTests
{
    /// <summary>Runs <paramref name="check"/> with the theme forced light, restoring what it was after.</summary>
    private static void WithForcedTheme(Action check)
    {
        bool? before = WindowsTheme.ForcedDark;
        try
        {
            WindowsTheme.ForcedDark = false;
            check();
        }
        finally
        {
            WindowsTheme.ForcedDark = before;
        }
    }

    /// <summary>Changes the theme and tells the windows, from another thread as Windows does, then lets their threads handle it.</summary>
    private static void ChangeTheme(bool dark)
    {
        WindowsTheme.ForcedDark = dark;
        Task.Run(WindowsTheme.NotifyChanged).Wait();
        Application.DoEvents();
    }

    [Fact]
    public void TheSettingsWindow_TakesUpTheNewPalette_WhenTheThemeChangesWhileItIsOpen()
    {
        WithForcedTheme(() =>
        {
            using var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);
            _ = window.Handle;
            Assert.Equal(WindowsTheme.Of(dark: false).Base, window.BackColor);

            ChangeTheme(dark: true);

            Assert.Equal(WindowsTheme.Of(dark: true).Base, window.BackColor);
            Assert.Equal(WindowsTheme.Of(dark: true).Text, window.ForeColor);
            Assert.Equal(WindowsTheme.Of(dark: true).Card, TextWalk.Descendants(window).OfType<Card>().First().BackColor);
        });
    }

    [Fact]
    public void TheWelcome_TakesUpTheNewPalette_AndDrawsItsPicturesAgain_WhenTheThemeChangesWhileItIsOpen()
    {
        WithForcedTheme(() =>
        {
            using var window = new WelcomeWindow(new WelcomeFacts(true, null, null), new TraySettings(), startWithWindows: false);
            _ = window.Handle;
            PictureBox sketch = window.Controls.Find("TaskbarSketch", searchAllChildren: true).OfType<PictureBox>().Single();
            Assert.Equal(WindowsTheme.Of(dark: false).Base, window.BackColor);      // the base ground: each page's stage is the card
            using (var light = new Bitmap(sketch.Image!))
            {
                Assert.Equal(WindowsTheme.Of(dark: false).Fill.ToArgb(), light.GetPixel(100, 6).ToArgb());
            }

            ChangeTheme(dark: true);

            Assert.Equal(WindowsTheme.Of(dark: true).Base, window.BackColor);
            using var dark = new Bitmap(sketch.Image!);
            Assert.Equal(WindowsTheme.Of(dark: true).Fill.ToArgb(), dark.GetPixel(100, 6).ToArgb());
        });
    }

    [Fact]
    public void ThePanel_TakesUpTheNewPalette_WhenTheThemeChangesWhileItIsOpen()
    {
        WithForcedTheme(() =>
        {
            using var panel = new InfoPanel();
            _ = panel.Handle;
            Assert.Equal(WindowsTheme.Of(dark: false).Surface, panel.BackColor);

            ChangeTheme(dark: true);

            Assert.Equal(WindowsTheme.Of(dark: true).Surface, panel.BackColor);
        });
    }

    [Fact]
    public void AWindowThatIsGone_IsNotFollowedAnyMore_AndItsGoingCostsNothing()
    {
        WithForcedTheme(() =>
        {
            var window = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);
            _ = window.Handle;
            window.Dispose();

            Exception? thrown = Record.Exception(() => ChangeTheme(dark: true));

            Assert.Null(thrown);
        });
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Strings = TrayKey.Tray.Resources.Strings;

namespace TrayKey.Tray.Tests;

/// <summary>Settings' way back to the welcome, and what keeps the window on a small screen.</summary>
[Collection(WindowsCollection.Name)]
public class SettingsWelcomeTests
{
    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static SettingsWindow Make() => new(new TraySettings(), startWithWindows: false, (_, _) => null);

    private static SettingsWindow ShownOffScreen(SettingsWindow window)
    {
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();
        return window;
    }

    /// <summary>What a failing height check needs to be read: the runner's screen is 1024 by 768, and Windows holds a window to the
    /// screen's size.</summary>
    private static string Describe(SettingsWindow window) =>
        $"client {window.ClientSize}, non-client {window.Height - window.ClientSize.Height}, scrolls {window.Scrolls}, screen " +
            $"{Screen.PrimaryScreen!.Bounds.Size}";

    private static Button WelcomeButton(Control window) =>
        Descendants(window).OfType<Button>().Single(button => button.Text == Strings.Settings_ShowWelcome);

    /// <summary>The controls Tab reaches, in the order it reaches them, starting from the window.</summary>
    private static List<Control> TabOrder(Control window)
    {
        var order = new List<Control>();
        Control? next = window;
        for (int step = 0; step < 400; step++)
        {
            next = window.GetNextControl(next, forward: true);
            if (next is null || order.Contains(next))
            {
                break;
            }

            if (next.TabStop)
            {
                order.Add(next);
            }
        }

        return order;
    }

    [Fact]
    public void TheShowTheWelcomeButton_IsInTheAboutCard_AfterTheShortcuts_AndBeforeClose_AndHasANameToSpeak()
    {
        using SettingsWindow window = ShownOffScreen(Make());
        Button welcome = WelcomeButton(window);
        Button close = Descendants(window).OfType<Button>().Single(button => button.Text == Strings.Settings_Close);
        HotkeyBox lastHotkey = Descendants(window).OfType<HotkeyBox>().Last();

        Assert.NotNull(welcome.Parent!.Parent as Card);
        Assert.True(welcome.TabStop);
        Assert.StartsWith(welcome.Text, welcome.AccessibleName, StringComparison.Ordinal);
        List<Control> tab = TabOrder(window);
        Assert.True(tab.IndexOf(welcome) > tab.IndexOf(lastHotkey), "Tab reaches it after the shortcuts, in reading order");
        Assert.True(tab.IndexOf(welcome) < tab.IndexOf(close));
        Assert.Same(close, tab[^1]);
        Rectangle welcomeAt = window.RectangleToClient(welcome.RectangleToScreen(welcome.ClientRectangle));
        Rectangle hotkeyAt = window.RectangleToClient(lastHotkey.RectangleToScreen(lastHotkey.ClientRectangle));
        Assert.True(welcomeAt.Top > hotkeyAt.Top, "and it is below the shortcuts on the screen");
    }

    [Fact]
    public void PressingIt_AsksForTheWelcome_OnceEachTime_AndChangesNoSetting()
    {
        int asked = 0;
        var changes = new List<string>();
        using SettingsWindow window = ShownOffScreen(Make());
        window.WelcomeRequested += (_, _) => asked++;
        window.Changed += (_, _) => changes.Add("changed");
        window.StartWithWindowsChanged += (_, _) => changes.Add("startup");

        WelcomeButton(window).PerformClick();
        WelcomeButton(window).PerformClick();

        Assert.Equal(2, asked);
        Assert.Empty(changes);
    }

    [Fact]
    public void OnAScreenWithRoomForIt_TheWindowIsNeverTallerThan720LogicalPixels_AndScrollsOnlyIfTheCardsAreTallerThanThat()
    {
        using SettingsWindow window = Make();
        window.WorkingArea = new Rectangle(0, 0, 3000, 3000);

        window.FitToContent();

        Assert.True(window.Height <= window.LogicalToDeviceUnits(720), $"{window.Height} px tall: {Describe(window)}");
        Assert.Equal(window.Viewport.ContentHeight > window.Viewport.ClientSize.Height, window.Scrolls);
        Assert.False(window.Viewport.ContentHeight < window.Viewport.ClientSize.Height, "no empty room under the last card");
    }

    [Theory]
    [InlineData(600)]
    [InlineData(720)]
    public void OnASmallScreen_TheWindowIsNeverTallerThanTheWorkingAreaLessTheMargin_AndScrollsInstead(int workingAreaHeight)
    {
        using SettingsWindow window = Make();
        window.WorkingArea = new Rectangle(0, 0, 1366, workingAreaHeight);

        window.FitToContent();

        Assert.True(window.Scrolls);
        Assert.True(window.Height <= workingAreaHeight - window.LogicalToDeviceUnits(32),
            $"{window.Height} px tall in a working area of {workingAreaHeight}: {Describe(window)}");
        Assert.Equal(window.LogicalToDeviceUnits(600), window.ClientSize.Width);
    }

    [Fact]
    public void ShownOnASmallerScreenThanItWasBuiltOn_TheWindowIsFittedAgain()
    {
        // CenterScreen picks the screen when the window is shown, which need not be the one the constructor measured (a 1366 by 768
        // screen beside a larger one).
        using SettingsWindow window = Make();
        window.WorkingArea = new Rectangle(0, 0, 1366, 600);

        ShownOffScreen(window);
        Application.DoEvents();

        Assert.True(window.Scrolls);
        Assert.True(window.Height <= 600, $"{window.Height} px tall in a working area of 600: {Describe(window)}");
    }

    [Fact]
    public void WhenTheWindowScrolls_FocusingTheLastButton_ScrollsItIntoView_AndTheFootStaysPut()
    {
        using SettingsWindow window = Make();
        window.WorkingArea = new Rectangle(0, 0, 1366, 600);
        ShownOffScreen(window);
        Application.DoEvents();
        ScrollViewport viewport = window.Viewport;
        Button welcome = WelcomeButton(window);
        Button close = Descendants(window).OfType<Button>().Single(button => button.Text == Strings.Settings_Close);
        bool InView() => viewport.ClientRectangle.Contains(viewport.RectangleToClient(welcome.RectangleToScreen(welcome.ClientRectangle)));
        Assert.False(InView(), "the last card starts below the fold");
        Rectangle footAt = window.RectangleToClient(close.RectangleToScreen(close.ClientRectangle));

        window.ActiveControl = welcome;
        if (!welcome.Focused)
        {
            // Windows gives the focus to the foreground application only: when the test host is not it (someone is using the machine), the button
            // never receives the focus its viewport waits for. Say so to the button as the focus would, so the viewport's answer is what is tested.
            typeof(Control).GetMethod("OnGotFocus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(welcome, [EventArgs.Empty]);
        }

        Assert.True(InView(), "Tab to the last button shows it");
        Assert.Equal(footAt, window.RectangleToClient(close.RectangleToScreen(close.ClientRectangle)));       // the foot did not scroll
    }
}

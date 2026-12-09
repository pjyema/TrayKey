// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The settings window as a layout: never taller than the screen allows, scrolling only when its cards need it, nothing under the scroll
/// bar, no horizontal scroll, every control reachable by Tab and wholly in view when it has the focus, the wheel over a card scrolling the
/// window, and a change of language refitting it without losing its place, in English, Spanish and the pseudo-locale.</summary>
[Collection(WindowsCollection.Name)]
public class SettingsLayoutTests
{
    public static TheoryData<string> Languages => ["en", "es", "qps-ploc"];

    private static SettingsWindow Make(UiLanguage language) =>
        new(new TraySettings(), startWithWindows: false, (_, _) => null, windowsLanguage: () => language);

    /// <summary>The controls a person operates: boxes, switches, shortcut fields and buttons.</summary>
    private static IEnumerable<Control> Interactive(Control root) => TextWalk.Descendants(root)
        .Where(control => control is ChoiceBox or ToggleSwitch or HotkeyBox or FluentButton or LinkLabel);

    private static Rectangle InWindow(SettingsWindow window, Control control) =>
        window.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));

    [Theory]
    [InlineData("en", 600)]
    [InlineData("en", 720)]
    [InlineData("en", 900)]
    [InlineData("en", 3000)]
    [InlineData("es", 600)]
    [InlineData("es", 720)]
    [InlineData("qps-ploc", 600)]
    [InlineData("qps-ploc", 720)]
    [InlineData("qps-ploc", 3000)]
    public void TheWindowIsNeverTallerThanTheWorkingAreaLessTheMargin_NorThan720LogicalPixels_AndScrollsOnlyWhenTheCardsAreTaller(string tag,
        int workingAreaHeight)
    {
        UiLanguage language = UiLanguage.ForTools(tag)!;
        using (LanguageScope.Use(language))
        {
            using SettingsWindow window = Make(language);
            window.WorkingArea = new Rectangle(0, 0, 1366, workingAreaHeight);
            OffScreen.Shown(window);
            window.FitToContent();

            int cap = Math.Min(workingAreaHeight - window.LogicalToDeviceUnits(32), window.LogicalToDeviceUnits(720));
            Assert.True(window.Height <= cap, $"{window.Height} px tall, the most is {cap} (working area {workingAreaHeight})");
            Assert.Equal(window.Viewport.ContentHeight > window.Viewport.ClientSize.Height, window.Scrolls);
            Assert.True(window.Viewport.ContentHeight >= window.Viewport.ClientSize.Height, "no empty room under the last card");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryControlEndsAtLeastTwelveLogicalPixelsLeftOfTheScrollBar_AndNothingPastTheContent(string tag)
    {
        UiLanguage language = UiLanguage.ForTools(tag)!;
        using (LanguageScope.Use(language))
        {
            using SettingsWindow window = Make(language);
            window.WorkingArea = new Rectangle(0, 0, 1366, 720);
            OffScreen.Shown(window);
            window.FitToContent();
            ScrollViewport viewport = window.Viewport;
            int twelve = window.LogicalToDeviceUnits(12);

            Assert.Equal(viewport.ClientSize.Width - viewport.GutterWidth, viewport.Bar.Left);
            foreach (Control control in Interactive(viewport))
            {
                Rectangle at = viewport.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Assert.True(at.Right <= viewport.Bar.Left - twelve,
                    $"{control.GetType().Name} '{control.AccessibleName}' ends at {at.Right}, the bar starts at {viewport.Bar.Left}");
            }

            foreach (Control control in TextWalk.Descendants(viewport.Controls[0]))
            {
                Rectangle at = viewport.Controls[0].RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Assert.True(at.Right <= viewport.Controls[0].Width,
                    $"{control.GetType().Name} '{control.Text}' ends at {at.Right} of {viewport.Controls[0].Width}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void TabbingThroughEveryControl_BringsEachWhollyIntoView(string tag)
    {
        UiLanguage language = UiLanguage.ForTools(tag)!;
        using (LanguageScope.Use(language))
        {
            using SettingsWindow window = Make(language);
            window.WorkingArea = new Rectangle(0, 0, 1366, 600);
            OffScreen.Shown(window);
            window.FitToContent();
            Assert.True(window.Scrolls);

            int visited = 0;
            Control? next = window;
            for (int step = 0; step < 400; step++)
            {
                next = window.GetNextControl(next, forward: true);
                if (next is null)
                {
                    break;
                }

                if (!next.TabStop || !next.Enabled)
                {
                    continue;
                }

                window.ActiveControl = next;
                Rectangle at = InWindow(window, next);
                Assert.True(window.ClientRectangle.Contains(at),
                    $"{next.GetType().Name} '{next.AccessibleName}' at {at} is not wholly in the window {window.ClientRectangle}");
                visited++;
            }

            Assert.True(visited >= 14, $"only {visited} controls took Tab");
        }
    }

    [Fact]
    public void TheWheelOverACard_ScrollsTheWindow_AndNeverChangesASetting()
    {
        using SettingsWindow window = Make(UiLanguage.English);
        window.WorkingArea = new Rectangle(0, 0, 1366, 720);
        OffScreen.Shown(window);
        window.FitToContent();
        var changes = new List<string>();
        window.Changed += (_, _) => changes.Add("changed");
        Card card = TextWalk.Descendants(window).OfType<Card>().First();
        ChoiceBox language = TextWalk.Descendants(window).OfType<ChoiceBox>().First();

        Assert.True(WheelRouter.Route(card.Handle, -120));
        Assert.True(window.Viewport.Offset > 0);

        window.Viewport.Offset = 0;
        Assert.True(WheelRouter.Route(language.Handle, -120));
        Assert.True(window.Viewport.Offset > 0);
        Assert.Empty(changes);
    }

    [Fact]
    public void AChangeToSpanish_RefitsTheWindow_AndKeepsTheScrollPositionWithinWhatIsThere()
    {
        using SettingsWindow window = Make(UiLanguage.English);
        window.WorkingArea = new Rectangle(0, 0, 1366, 600);
        OffScreen.Shown(window);
        window.FitToContent();
        window.ScrollToEnd();
        Assert.True(window.Viewport.Offset > 0);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();

            int most = Math.Max(0, window.Viewport.ContentHeight - window.Viewport.ClientSize.Height);
            Assert.InRange(window.Viewport.Offset, 0, most);
            Assert.True(window.Height <= 600 - window.LogicalToDeviceUnits(32));
        }
    }

    [Fact]
    public void TheFoot_IsOutsideWhatScrolls_AndAlwaysInView()
    {
        using SettingsWindow window = Make(UiLanguage.English);
        window.WorkingArea = new Rectangle(0, 0, 1366, 600);
        OffScreen.Shown(window);
        window.FitToContent();
        Button close = TextWalk.Descendants(window).OfType<FluentButton>().Single(button => button.Text == "Close");

        Assert.False(window.Viewport.Contains(close));
        Assert.True(window.ClientRectangle.Contains(InWindow(window, close)));
        window.ScrollToEnd();
        Assert.True(window.ClientRectangle.Contains(InWindow(window, close)));
        Assert.Equal(window.Footer, close.Parent!);
    }

    [Fact]
    public void TheWindowIs600LogicalPixelsWide_AndTheCardsKeepTwentyFourFromBothEdges()
    {
        using SettingsWindow window = Make(UiLanguage.English);
        OffScreen.Shown(window);
        window.FitToContent();
        Card card = TextWalk.Descendants(window).OfType<Card>().First();
        Rectangle at = InWindow(window, card);

        Assert.Equal(window.LogicalToDeviceUnits(600), window.ClientSize.Width);
        Assert.InRange(at.Left, window.LogicalToDeviceUnits(24) - 1, window.LogicalToDeviceUnits(24) + 1);
        Assert.InRange(window.ClientSize.Width - at.Right, window.LogicalToDeviceUnits(24) - 1, window.LogicalToDeviceUnits(24) + 1);
    }
}

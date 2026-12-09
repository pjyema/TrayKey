// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>A window is shown cloaked, painted whole, and only then uncloaked, so that what appears is the finished window and not a frame with
/// nothing in it. The observer says each step the reveal takes, and what the window manager says about the window at the step.</summary>
[Collection(WindowsCollection.Name)]
public class RevealTests
{
    private const int DwmaCloaked = 14;

    private sealed class Steps : IDisposable
    {
        private readonly Form watched;

        public Steps(Form form)
        {
            watched = form;
            Reveal.Observer = (window, step) =>
            {
                if (window == watched)
                {
                    List.Add(step);
                    if (step == "painted")
                    {
                        CloakedWhenPainted = Cloaked(window);
                    }
                }
            };
        }

        public List<string> List { get; } = [];

        public bool? CloakedWhenPainted { get; private set; }

        public void Dispose() => Reveal.Observer = null;
    }

    private static bool? Cloaked(Form window) =>
        Dwmapi.DwmGetWindowAttribute(window.Handle, DwmaCloaked, out int value, sizeof(int)) == 0 ? value != 0 : null;

    private static InfoPanel HiddenPanel() => new()
    {
        StartPosition = FormStartPosition.Manual,
        Location = new Point(-32000, -32000),
        ShowInTaskbar = false,
        Opacity = 0,
    };

    [Fact]
    public void AFirstShow_CloaksTheWindowAsItIsMade_ShowsIt_PaintsItAll_AndUncloaksIt()
    {
        using InfoPanel panel = HiddenPanel();
        using var steps = new Steps(panel);

        panel.Show();

        Assert.Equal(["cloak", "shown", "painted", "uncloak"], steps.List);
        if (steps.CloakedWhenPainted == false)
        {
            Assert.Skip("this session's window manager would not cloak a window");
        }

        Assert.True(steps.CloakedWhenPainted);
        Assert.NotEqual(true, Cloaked(panel));       // it is there to be seen once it has been revealed
    }

    [Fact]
    public void AnotherShowAfterAHide_CloaksTheWindowThatIsAlreadyThere_Again()
    {
        using InfoPanel panel = HiddenPanel();
        panel.Show();
        panel.Hide();
        using var steps = new Steps(panel);

        panel.Show();

        Assert.Equal(["cloak", "shown", "painted", "uncloak"], steps.List);
    }

    [Fact]
    public void ShowingAWindowThatIsShownAlready_RevealsNothing_AndHidingIsAsItWas()
    {
        using InfoPanel panel = HiddenPanel();
        panel.Show();
        using var steps = new Steps(panel);

        panel.Show();
        panel.Hide();

        Assert.Empty(steps.List);
        Assert.False(panel.Visible);
    }

    [Fact]
    public void SettingsAndTheWelcome_AreRevealedToo()
    {
        using var settings = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null, null);
        using (var steps = new Steps(settings))
        {
            OffScreen.Shown(settings);
            Assert.Equal(["cloak", "shown", "painted", "uncloak"], steps.List);
        }

        using var welcome = new WelcomeWindow(new WelcomeFacts(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null),
            new TraySettings(), startWithWindows: false, openTaskbarSettings: () => true);
        using (var steps = new Steps(welcome))
        {
            OffScreen.Shown(welcome);
            Assert.Equal(["cloak", "shown", "painted", "uncloak"], steps.List);
        }
    }

    [Fact]
    public void ANotificationThatDoesNotTakeFocus_IsRevealedToo()
    {
        using var toast = new ToastWindow { Opacity = 0 };
        using var steps = new Steps(toast);

        toast.ShowText("Copied A minor, 128.0 BPM", new Point(-32000, -32000));

        Assert.Equal(["cloak", "shown", "painted", "uncloak"], steps.List);
    }

    [Fact]
    public void AWindowThatFailsToShow_IsUncloakedAnyway()
    {
        using InfoPanel panel = HiddenPanel();
        _ = panel.Handle;       // a window that is there to be cloaked
        using var steps = new Steps(panel);

        Assert.Throws<InvalidOperationException>(() => Reveal.SetVisible(panel, visible: true, _ => throw new InvalidOperationException()));

        Assert.Equal(["cloak", "uncloak"], steps.List);
    }
}

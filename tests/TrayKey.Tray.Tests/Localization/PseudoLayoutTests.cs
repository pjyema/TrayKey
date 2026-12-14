// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The pseudo-locale is about a third longer than English (German and Spanish run 30 % or more over it), and Spanish is what the app
/// ships. If a window can take both, it can take a translation: no control that is shown is pushed past the edge of what holds it, no text
/// is cut off, and the windows keep the width they are built to. Only across: a window is as tall as its rows, or scrolls. Spanish is not "a third
/// longer": a phrase can be twice as long as the English (the welcome's "Right-click the icon"), which is why the pseudo-locale alone was not enough.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class PseudoLayoutTests
{
    /// <summary>The controls, shown or not, whose right edge is past their parent's inside, with by how much. A pixel is allowed for
    /// rounding.</summary>
    private static List<string> Overflowing(Control root)
    {
        List<string> found = [];
        foreach (Control control in TextWalk.Descendants(root))
        {
            if (control == root || !control.Visible || control.Parent is not { } parent)
            {
                continue;
            }

            int inside = parent.DisplayRectangle.Right;      // the parent's padding is not room to put a control in
            if (control.Right > inside + 1 && control.Width > 0)
            {
                found.Add($"{control.GetType().Name} '{control.Name}' ('{control.Text}') ends at {control.Right}, {control.Right - inside} px " +
                    $"past its {parent.GetType().Name}, whose room ends at {inside}");
            }
        }

        return found;
    }

    /// <summary>
    /// The labels that have a height of their own (not sized by their text) and are shown, whose text needs more room than they have once it wraps:
    /// a longer language is cut off there. One line that ends in an ellipsis on purpose (a track's name) is not cut off by mistake.
    /// </summary>
    private static List<string> Clipped(Control root)
    {
        List<string> found = [];
        foreach (Label label in TextWalk.Descendants(root).OfType<Label>())
        {
            if (!label.Visible || label.AutoSize || label.AutoEllipsis || label.Text.Length == 0 || label.ClientSize.Width <= 0)
            {
                continue;
            }

            int needed = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.ClientSize.Width, 0), TextFormatFlags.WordBreak
                | TextFormatFlags.NoPrefix).Height;
            if (needed > label.ClientSize.Height + 2)
            {
                found.Add($"{label.GetType().Name} '{label.Name}' ('{label.Text}') needs {needed} px of height and has {label.ClientSize.Height}");
            }
        }

        return found;
    }

    [Fact]
    public void TheChecks_SeeACutOffLabel_AndAControlPushedPastItsParent()
    {
        using var form = new Form
        {
            ClientSize = new Size(120, 80),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000,
            -32000),
            ShowInTaskbar = false,
            Opacity = 0
        };
        var cut = new Label
        {
            AutoSize = false,
            Location = new Point(0, 0),
            Size = new Size(60, 14),
            Text = "A sentence that needs several lines at this width",
            Name = "Cut"
        };
        var wide = new Button { Location = new Point(40, 40), Size = new Size(200, 20), Text = "Wide", Name = "Wide" };
        form.Controls.AddRange([cut, wide]);
        form.Show();

        Assert.Single(Clipped(form), text => text.Contains("Cut", StringComparison.Ordinal));
        Assert.Single(Overflowing(form), text => text.Contains("Wide", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("es")]
    public void ThePanel_InEveryState_KeepsItsWidth_AndPushesNothingPastIt(string tag)
    {
        int logicalWidth;
        using (LanguageScope.Use(UiLanguage.English))
        {
            using InfoPanel english = OffScreen.Panel();
            english.ShowState(new PanelState());
            english.LayOutPending();
            logicalWidth = english.Width;
        }

        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            foreach ((string name, PanelState state) in SnapshotRunner.States())
            {
                using InfoPanel panel = OffScreen.Panel();
                panel.ShowState(state);
                panel.LayOutPending();

                Assert.Equal(logicalWidth, panel.Width);
                Assert.True(Overflowing(panel).Count == 0,
                    $"the panel, state '{name}':{Environment.NewLine}{string.Join(Environment.NewLine, Overflowing(panel))}");
                Assert.True(Clipped(panel).Count == 0,
                    $"the panel, state '{name}', cuts text off:{Environment.NewLine}{string.Join(Environment.NewLine, Clipped(panel))}");
            }
        }
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("es")]
    public void Settings_KeepsItsWidth_AndPushesNothingPastIt(string tag)
    {
        int englishWidth;
        using (LanguageScope.Use(UiLanguage.English))
        {
            using var english = new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null);
            englishWidth = english.Width;
        }

        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            using var window = OffScreen.Shown(new SettingsWindow(new TraySettings(), startWithWindows: false, (_, _) => null));

            Assert.Equal(englishWidth, window.Width);
            Assert.True(Overflowing(window).Count == 0, $"Settings:{Environment.NewLine}{string.Join(Environment.NewLine, Overflowing(window))}");
            Assert.True(Clipped(window).Count == 0,
                $"Settings cuts text off:{Environment.NewLine}{string.Join(Environment.NewLine, Clipped(window))}");
        }
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("es")]
    public void TheWelcome_KeepsItsWidth_AndPushesNothingPastIt_OnEveryPage(string tag)
    {
        var facts = new WelcomeFacts(KeyModelPresent: false, PanelHotkey: null, CopyHotkey: null);
        int englishWidth;
        using (LanguageScope.Use(UiLanguage.English))
        {
            using var english = new WelcomeWindow(facts, new TraySettings(), startWithWindows: false);
            englishWidth = english.Width;
        }

        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            using var window = OffScreen.Shown(new WelcomeWindow(facts, new TraySettings(), startWithWindows: false));
            for (int page = 0; page < WelcomeContent.PageCount; page++)
            {
                window.GoTo(page);

                Assert.Equal(englishWidth, window.Width);
                Assert.True(Overflowing(window).Count == 0,
                    $"the welcome, page {page + 1}:{Environment.NewLine}{string.Join(Environment.NewLine, Overflowing(window))}");
                Assert.True(Clipped(window).Count == 0,
                    $"the welcome, page {page + 1}, cuts text off:{Environment.NewLine}{string.Join(Environment.NewLine, Clipped(window))}");
            }
        }
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("es")]
    public void TheUpdateWindow_KeepsItsWidth_AndPushesNothingPastIt_AtEveryStage(string tag)
    {
        ReleaseInfo release = UpdateWindowTests.Release();
        Action<UpdateWindow>[] stages =
        [
            window => window.ShowOffer(release, installable: true),
            window => window.ShowOffer(release, installable: false),
            window => window.ShowDownloading(new DownloadProgress(10_000_000, 52_788_881)),
            window => window.ShowVerifying(),
            window => window.ShowClosing(),
            window => window.ShowFailed(UpdateFailure.DownloadStopped, release),
            window => window.ShowFailed(UpdateFailure.ChecksumFailed, release),
            window => window.ShowFailed(UpdateFailure.NotInstalledCopy, release),
        ];
        int englishWidth;
        using (LanguageScope.Use(UiLanguage.English))
        {
            // Measured once shown: the form's own default width stands until the window has laid itself out.
            using var english = OffScreen.Shown(new UpdateWindow("1.0.1"));
            english.ShowOffer(release, installable: true);
            englishWidth = english.Width;
        }

        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            foreach (Action<UpdateWindow> stage in stages)
            {
                using var window = OffScreen.Shown(new UpdateWindow("1.0.1"));
                stage(window);

                Assert.Equal(englishWidth, window.Width);
                Assert.True(Overflowing(window).Count == 0,
                    $"the update window, {window.Stage}:{Environment.NewLine}{string.Join(Environment.NewLine, Overflowing(window))}");
                Assert.True(Clipped(window).Count == 0,
                    $"the update window, {window.Stage}, cuts text off:{Environment.NewLine}{string.Join(Environment.NewLine, Clipped(window))}");
                Assert.True(window.Height <= window.WorkingArea.Height, $"the update window, {window.Stage}, is taller than the screen");
            }
        }
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("es")]
    public void TheAnalysisWindow_PushesNothingPastItsEdge_InEveryState(string tag)
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused, () => throw new InvalidOperationException(),
            (_, _) => { });
        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            using var window = OffScreen.Shown(new AnalysisWindow(bindings));
            Action<AnalysisWindow>[] states =
            [
                w =>
                {
                    w.ShowAnalysing(@"C:\music\Strobe.flac");
                    foreach (SongStage stage in new[] { SongStage.Reading, SongStage.KeyAndTempo, SongStage.Beats, SongStage.Chords })
                    {
                        w.ShowStage(new SongProgress(stage));
                    }
                },
                w => w.ShowReport(SnapshotRunner.AnalysisReport()),
                w => w.ShowReport(SnapshotRunner.AnalysisReport(withChords: false)),
                w => w.ShowProblem(AnalysisProblem.Unreadable),
                w => w.ShowProblem(AnalysisProblem.TooLong),
            ];
            foreach (Action<AnalysisWindow> state in states)
            {
                state(window);

                Assert.True(Overflowing(window).Count == 0,
                    $"the analysis window:{Environment.NewLine}{string.Join(Environment.NewLine, Overflowing(window))}");
            }
        }
    }
}

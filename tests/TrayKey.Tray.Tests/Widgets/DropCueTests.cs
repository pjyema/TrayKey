// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;

namespace TrayKey.Tray.Tests;

/// <summary>The cue a person sees while a song is dragged over the panel or the analysis window: a ring round the client area and a pill that
/// says to let go. Only an acceptable song shows it; it never lays anything out, and with motion off it is there at once and nothing runs.</summary>
[Collection(WindowsCollection.Name)]
public sealed class DropCueTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "kft-dropcue-" + Guid.NewGuid().ToString("N"));

    private static AnalysisBindings Bindings() => new(
        () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused, () => throw new InvalidOperationException("no parts"),
        (_, _) => { });

    private static string File(string name)
    {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, name);
        System.IO.File.WriteAllBytes(path, [0]);
        return path;
    }

    private static DataObject Song(params string[] files) => new(DataFormats.FileDrop, files);

    private static void Raise(Control control, string method, object argument)
    {
        MethodInfo handler = typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!;
        handler.Invoke(control, [argument]);
    }

    private static IDataObject[] Unacceptable() =>
        [new DataObject(DataFormats.Text, "x"), Song(File("a.txt")), Song(File("a.wav"), File("b.wav"))];

    private static DragEventArgs Drag(IDataObject data) => new(data, 0, 5, 5, DragDropEffects.Copy, DragDropEffects.None);

    private static InfoPanel Panel(SteppedTime time, bool windowsAnimates)
    {
        var panel = new InfoPanel(time, () => windowsAnimates)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
            Pinned = true,
        };
        panel.ShowState(new PanelState { Animate = true });
        panel.Show();
        return panel;
    }

    [Fact]
    public void ASongOverThePanel_ShowsTheCue_AndAnythingElseDoesNot()
    {
        using InfoPanel panel = OffScreen.Panel(pinned: true);

        foreach (IDataObject data in Unacceptable())
        {
            Raise(panel, "OnDragEnter", Drag(data));
            Assert.False(panel.DropCue.Visible);
            Raise(panel, "OnDragLeave", EventArgs.Empty);
        }

        Raise(panel, "OnDragEnter", Drag(Song(File("song.flac"))));
        Assert.True(panel.DropCue.Visible);
    }

    [Fact]
    public void ASongOverTheWindow_ShowsTheCue_AndAnythingElseDoesNot()
    {
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(Bindings()));

        foreach (IDataObject data in Unacceptable())
        {
            Raise(window, "OnDragEnter", Drag(data));
            Assert.False(window.DropCue.Visible);
            Raise(window, "OnDragLeave", EventArgs.Empty);
        }

        Raise(window, "OnDragEnter", Drag(Song(File("song.flac"))));
        Assert.True(window.DropCue.Visible);
    }

    [Fact]
    public void TheCueGoesOnLeaveDropAndHide()
    {
        using InfoPanel panel = OffScreen.Panel(pinned: true);
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(Bindings()));
        string song = File("song.flac");

        (Control, Func<bool>)[] both = [(panel, () => panel.DropCue.Visible), (window, () => window.DropCue.Visible)];
        foreach ((Control owner, Func<bool> shown) in both)
        {
            Raise(owner, "OnDragEnter", Drag(Song(song)));
            Assert.True(shown());
            Raise(owner, "OnDragLeave", EventArgs.Empty);
            Assert.False(shown());

            Raise(owner, "OnDragEnter", Drag(Song(song)));
            Raise(owner, "OnDragDrop", Drag(Song(song)));
            Assert.False(shown());

            Raise(owner, "OnDragEnter", Drag(Song(song)));
            owner.Hide();
            Assert.False(shown());
        }
    }

    [Fact]
    public void ACueThatWasUpWhenTheOwnerHid_DoesNotComeBackWhenItIsShownAgain()
    {
        using InfoPanel panel = OffScreen.Panel(pinned: true);
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(Bindings()));

        foreach (Form owner in new Form[] { panel, window })
        {
            Raise(owner, "OnDragEnter", Drag(Song(File("song.flac"))));
            owner.Hide();
            owner.Show();
            DropCue cue = owner is InfoPanel shown ? shown.DropCue : ((AnalysisWindow)owner).DropCue;
            Assert.False(cue.Visible, owner.GetType().Name);
        }
    }

    [Fact]
    public void TheCue_NeverLaysOut()
    {
        using InfoPanel panel = OffScreen.Panel(pinned: true);
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(Bindings()));
        string song = File("song.flac");
        int panelLayouts = panel.LayoutCount, windowLayouts = window.LayoutCount;

        foreach (Control owner in new Control[] { panel, window })
        {
            Raise(owner, "OnDragEnter", Drag(Song(song)));
            Raise(owner, "OnDragOver", Drag(Song(song)));
            Raise(owner, "OnDragLeave", EventArgs.Empty);
        }

        Assert.Equal(panelLayouts, panel.LayoutCount);
        Assert.Equal(windowLayouts, window.LayoutCount);
    }

    [Fact]
    public void WithMotionOff_TheCueIsThereAtOnce_AndNoClockRuns()
    {
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time, windowsAnimates: false);
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(Bindings(), time, () => false));

        Raise(panel, "OnDragEnter", Drag(Song(File("song.flac"))));
        Raise(window, "OnDragEnter", Drag(Song(File("song.flac"))));

        Assert.Equal(1, panel.DropCue.Fade);
        Assert.Equal(1, window.DropCue.Fade);
        Assert.False(panel.Clock.IsRunning);
        Assert.False(window.Clock.IsRunning);
    }

    [Fact]
    public void WithMotionOn_TheCueFadesIn_AndTheClockStopsByItself()
    {
        var time = new SteppedTime();
        using InfoPanel panel = Panel(time, windowsAnimates: true);
        Raise(panel, "OnDragEnter", Drag(Song(File("song.flac"))));

        Assert.True(panel.DropCue.Fade < 1);
        Assert.True(panel.Clock.IsRunning);

        for (int i = 0; i < 40 && panel.Clock.IsRunning; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(8));
            panel.Clock.TickForTest();
        }

        Assert.Equal(1, panel.DropCue.Fade);
        Assert.False(panel.Clock.IsRunning);
    }

    [Fact]
    public void TheCueRegion_LeavesTheMiddleOpen()
    {
        using AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(Bindings()));
        Raise(window, "OnDragEnter", Drag(Song(File("song.flac"))));
        DropCue cue = window.DropCue;
        int dpi = cue.DeviceDpi;
        Size size = cue.Size;

        Assert.Equal(window.ClientSize, size);
        Assert.False(cue.CoversPoint(new Point(size.Width / 2, size.Height / 3)));
        Assert.True(cue.CoversPoint(new Point(LogicalUnits.ToDevice(DropCue.RingInset + 1, dpi), size.Height / 2)));
        Assert.True(cue.CoversPoint(new Point(size.Width / 2, size.Height / 2)));       // the pill sits in the middle
    }

    [Fact]
    public void TheWords_AreInEnglishAndSpanish_AndThePillFitsThePanelInEveryLanguage()
    {
        Assert.Equal("Drop to analyse", TrayKey.Tray.Resources.Strings.Analysis_DropCue);
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Suelta para analizar", TrayKey.Tray.Resources.Strings.Analysis_DropCue);
        }

        foreach (UiLanguage language in new[] { UiLanguage.English, UiLanguage.Spanish, UiLanguage.Pseudo })
        {
            using (LanguageScope.Use(language))
            {
                using InfoPanel panel = OffScreen.Panel(pinned: true);
                Raise(panel, "OnDragEnter", Drag(Song(File("song.flac"))));
                Assert.True(panel.DropCue.PillBounds.Width <= LogicalUnits.ToDevice(340, panel.DropCue.DeviceDpi), language.ToString());
                Assert.True(panel.DropCue.PillBounds.Width > 0);
            }
        }
    }
}

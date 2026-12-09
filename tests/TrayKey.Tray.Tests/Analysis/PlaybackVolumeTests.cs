// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The volume of the song in the window: the slider and the mute button set the player's, a new song keeps it, mute keeps the slider's
/// value, the choice is remembered, and the keys (Up, Down, M) work it.</summary>
[Collection(WindowsCollection.Name)]
public sealed class PlaybackVolumeTests
{
    private static AnalysisWindow Done(FakeFilePlayback fake, List<int>? saved = null, int volume = 100)
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings { PlaybackVolume = volume }, () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { })
        {
            NewPlayer = () => fake,
            Change = change => saved?.Add(change(new TraySettings()).PlaybackVolume),
        };
        AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, new SteppedTime(), () => true));
        window.ShowAnalysing(@"C:\music\Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(beats: true));
        Application.DoEvents();
        return window;
    }

    private static RestingFocus Resting(AnalysisWindow window) => window.Controls.OfType<RestingFocus>().Single();

    [Fact]
    public void TheSlider_SetsThePlayersVolume_AndASongKeepsIt()
    {
        var fake = new FakeFilePlayback();
        using AnalysisWindow window = Done(fake);
        window.TogglePlayback();

        window.SetVolume(30);
        Assert.Equal(0.3, fake.Volume, 3);
        Assert.Equal(30, window.Transport.VolumeSlider.Value);

        window.ShowAnalysing(@"C:\music\Other.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(beats: true));
        window.TogglePlayback();
        Assert.Equal(0.3, fake.Volume, 3);
    }

    [Fact]
    public void ThePlayer_StartsAtTheRememberedVolume()
    {
        var fake = new FakeFilePlayback();
        using AnalysisWindow window = Done(fake, volume: 40);

        window.TogglePlayback();

        Assert.Equal(0.4, fake.Volume, 3);
        Assert.Equal(40, window.Transport.VolumeSlider.Value);
    }

    [Fact]
    public void Mute_SilencesTheOutput_AndKeepsTheSlidersValue()
    {
        var fake = new FakeFilePlayback();
        using AnalysisWindow window = Done(fake, volume: 60);
        window.TogglePlayback();

        window.ToggleMute();
        Assert.Equal(0, fake.Volume);
        Assert.Equal(60, window.Transport.VolumeSlider.Value);
        Assert.True(window.IsMuted);

        window.ToggleMute();
        Assert.Equal(0.6, fake.Volume, 3);
        Assert.False(window.IsMuted);

        window.ToggleMute();
        window.SetVolume(20);       // moving the slider while muted brings the sound back
        Assert.False(window.IsMuted);
        Assert.Equal(0.2, fake.Volume, 3);
    }

    [Fact]
    public void TheVolume_IsRemembered_ButMuteIsNot()
    {
        var saved = new List<int>();
        using AnalysisWindow window = Done(new FakeFilePlayback(), saved);

        window.SetVolume(70, commit: true);
        window.ToggleMute();

        Assert.Equal([70], saved);
    }

    [Fact]
    public void TheVolume_SurvivesTheSettingsFile_AndAnOldFileReadsFull()
    {
        string path = Path.Combine(Path.GetTempPath(), "kft-volume-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new SettingsStore(path);
            store.Save(new TraySettings { PlaybackVolume = 35 });
            Assert.Equal(35, store.Load().PlaybackVolume);

            File.WriteAllText(path, "{ \"Version\": 4 }");
            Assert.Equal(100, store.Load().PlaybackVolume);

            File.WriteAllText(path, "{ \"PlaybackVolume\": 900 }");
            Assert.Equal(100, store.Load().PlaybackVolume);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Up_Down_AndM_WorkTheVolume_AndTheTimelineAndTheSliderKeepTheirKeys()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback(), volume: 50);
        var timeline = (ChordTimeline)window.Controls.Find("AnalysisChordTimeline", searchAllChildren: true).Single();

        Assert.True(window.ProcessKey(Resting(window), Keys.Up));
        Assert.Equal(55, window.Transport.VolumeSlider.Value);
        Assert.True(window.ProcessKey(window.OpenButton, Keys.Down));
        Assert.Equal(50, window.Transport.VolumeSlider.Value);

        Assert.False(window.ProcessKey(timeline, Keys.Up));
        Assert.False(window.ProcessKey(window.Transport.VolumeSlider, Keys.Up));      // the slider moves itself
        Assert.False(window.ProcessKey(window.Transport.VolumeSlider, Keys.Left));
        Assert.Equal(50, window.Transport.VolumeSlider.Value);

        Assert.True(window.ProcessKey(Resting(window), Keys.M));
        Assert.True(window.IsMuted);
        Assert.True(window.ProcessKey(window.OpenButton, Keys.M));
        Assert.False(window.IsMuted);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("qps-ploc")]
    public void TheFootFits_AtTheSmallestWidth_InEnglishSpanishAndPseudo(string tag)
    {
        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            using AnalysisWindow window = Done(new FakeFilePlayback());
            window.ClientSize = new Size(window.LogicalToDeviceUnits(AnalysisWindow.MinimumLogicalWidth), window.ClientSize.Height);
            window.ApplyText();
            Application.DoEvents();

            Control foot = window.Controls.Find("AnalysisFoot", searchAllChildren: true).Single();
            Rectangle transport = window.Transport.Bounds, open = window.OpenButton.Bounds;
            var inFoot = new Rectangle(Point.Empty, foot.Size);
            Assert.True(inFoot.Contains(transport) && inFoot.Contains(open), $"{tag}: {transport} {open}");
            Assert.True(transport.Right <= open.Left, $"{tag}: {transport} {open}");
            Assert.True(window.Transport.VolumeSlider.Bounds.Right <= window.Transport.Width);
            Assert.Equal(window.Transport.MuteButton.Height, window.Transport.VolumeSlider.Height);
            Assert.True(window.Transport.Height <= foot.Height, $"{tag}: the transport is {window.Transport.Height} tall in a foot of {foot.Height}");
        }
    }

    [Fact]
    public void TheVolumeWords_ExistInEnglishAndSpanish_AndTheSliderHasANameAndATip()
    {
        using AnalysisWindow window = Done(new FakeFilePlayback());

        Assert.Equal("Volume", window.Transport.VolumeSlider.AccessibleName);
        Assert.Contains("Up", window.TipFor(window.Transport.VolumeSlider));
        Assert.Equal("Mute (M)", window.Transport.MuteButton.AccessibleName);
        window.ToggleMute();
        Assert.Equal("Unmute (M)", window.Transport.MuteButton.AccessibleName);
        Assert.Equal("Unmute (M)", window.TipFor(window.Transport.MuteButton));

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();
            Assert.Equal("Volumen", window.Transport.VolumeSlider.AccessibleName);
            Assert.Equal("Activar sonido (M)", window.Transport.MuteButton.AccessibleName);
        }
    }
}

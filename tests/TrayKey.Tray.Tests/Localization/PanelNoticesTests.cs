// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class PanelNoticesTests
{
    [Fact]
    public void AnUnheardPlayer_IsNamed_WithTheOutputBeingListenedTo_AndWhatToDo()
    {
        PanelNotice notice = PanelNotices.Unheard(new NowPlaying("Strobe", "deadmau5", "Spotify.exe"), "Speakers (Realtek Audio)");

        Assert.Equal("Can't hear Spotify", notice.Title);
        Assert.StartsWith("Spotify says it is playing, but no sound is reaching Speakers (Realtek Audio)", notice.Lines[0], StringComparison.Ordinal);
        Assert.Contains("exclusive mode", notice.Lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain("Strobe", string.Join(" ", notice.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnheardPlayerWithNoReadableName_IsThePlayer_AndNoDeviceIsTheDefaultOutput()
    {
        PanelNotice notice = PanelNotices.Unheard(new NowPlaying("Strobe", "deadmau5", "0123456789ABCDEF"), device: null);

        Assert.Equal("Can't hear the player", notice.Title);
        Assert.StartsWith("The player says it is playing, but no sound is reaching the default output", notice.Lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheMissingModelNotice_SaysHowToRestoreIt_AndThatTheAppStartsAgain()
    {
        string text = string.Join(" ", PanelNotices.ModelMissing.Lines);

        Assert.Contains(@"models\traykey-key.onnx", text, StringComparison.Ordinal);
        Assert.Contains("start it again", text, StringComparison.Ordinal);
    }
}

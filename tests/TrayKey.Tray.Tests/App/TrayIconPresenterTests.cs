// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The tray icon is redrawn when what it shows changes and not otherwise, and the icon it leaves behind is destroyed.</summary>
[Collection(WindowsCollection.Name)]
public sealed class TrayIconPresenterTests
{
    private static ListeningReading Playing(string key, bool settled = true) => new(
        ListeningState.Listening,
        new KeyEstimate(KeyNotation.Parse(key), 0.9, 0.95, settled, 15),
        null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero);

    private static TrayIconPresenter Presenter(ContextMenuStrip menu) => new(menu, () => { }, visible: false);

    [Fact]
    public void BeforeTheFirstUpdate_ThereIsNoIcon()
    {
        using var menu = new ContextMenuStrip();
        using TrayIconPresenter presenter = Presenter(menu);

        Assert.Null(presenter.Current);
    }

    [Fact]
    public void TheSameThingAgain_KeepsTheIconItHas()
    {
        using var menu = new ContextMenuStrip();
        using TrayIconPresenter presenter = Presenter(menu);
        presenter.Update(Playing("A minor"), paused: false, KeyNotationStyle.Musical);
        Icon first = presenter.Current!;

        presenter.Update(Playing("A minor"), paused: false, KeyNotationStyle.Musical);

        Assert.Same(first, presenter.Current);
    }

    [Fact]
    public void AnotherKey_DrawsAnotherIcon_AndDestroysTheOldOne()
    {
        using var menu = new ContextMenuStrip();
        using TrayIconPresenter presenter = Presenter(menu);
        presenter.Update(Playing("A minor"), paused: false, KeyNotationStyle.Musical);
        Icon old = presenter.Current!;

        presenter.Update(Playing("C major"), paused: false, KeyNotationStyle.Musical);

        Assert.NotSame(old, presenter.Current);
        Assert.Throws<ObjectDisposedException>(() => old.Handle);
    }

    [Fact]
    public void AKeyStillBeingFound_IsNotTheSameIconAsASettledOne()
    {
        using var menu = new ContextMenuStrip();
        using TrayIconPresenter presenter = Presenter(menu);
        presenter.Update(Playing("A minor"), paused: false, KeyNotationStyle.Musical);
        Icon settled = presenter.Current!;

        presenter.Update(Playing("A minor", settled: false), paused: false, KeyNotationStyle.Musical);

        Assert.NotSame(settled, presenter.Current);
    }

    [Fact]
    public void Pausing_ShowsTheGreyNoteInsteadOfTheKey()
    {
        using var menu = new ContextMenuStrip();
        using TrayIconPresenter presenter = Presenter(menu);
        presenter.Update(Playing("A minor"), paused: false, KeyNotationStyle.Musical);
        Icon playing = presenter.Current!;

        presenter.Update(Playing("A minor"), paused: true, KeyNotationStyle.Musical);

        Assert.NotSame(playing, presenter.Current);
    }

    [Fact]
    public void TheTooltip_IsWhatWasSet()
    {
        using var menu = new ContextMenuStrip();
        using TrayIconPresenter presenter = Presenter(menu);

        presenter.Tooltip = "8A - 128 BPM";

        Assert.Equal("8A - 128 BPM", presenter.Tooltip);
    }
}

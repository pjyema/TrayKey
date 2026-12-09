// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class TempoDisplayTests
{
    private static readonly NowPlaying First = new("Song One", "Artist A", "Spotify");

    private static TempoEstimate Tempo(double bpm) => new(bpm, 0.9, IsSettled: true, EvidenceSeconds: 15);

    private static TempoDisplay NewDisplay(BpmRange range = BpmRange.Auto) => new() { Range = range };

    [Fact]
    public void ANullTrack_IsRefused_NotDereferenced()
    {
        Assert.Throws<ArgumentNullException>(() => NewDisplay().ShownTrack(null!));
    }

    [Fact]
    public void TheTempoShown_IsTheDetectedOne_FoldedIntoTheRange()
    {
        Assert.Equal(87, NewDisplay().Shown(Tempo(87))!.Bpm);
        Assert.Equal(87, NewDisplay(BpmRange.From70To140).Shown(Tempo(174))!.Bpm);
        Assert.Null(NewDisplay().Shown(null));
    }

    [Fact]
    public void ATrackOfTheList_IsFoldedTheSameWay_AndKeepsEverythingElse()
    {
        var entry = new TrackEntry(First, null, Tempo(174));

        TrackEntry shown = NewDisplay(BpmRange.From70To140).ShownTrack(entry);

        Assert.Equal(87, shown.Tempo!.Bpm);
        Assert.Equal(First, shown.Track);
        Assert.Null(NewDisplay().ShownTrack(entry with { Tempo = null }).Tempo);
    }

    [Fact]
    public void AChangeOfRange_AppliesToTheNextTempoShown()
    {
        TempoDisplay display = NewDisplay();
        Assert.Equal(174, display.Shown(Tempo(174))!.Bpm);

        display.Range = BpmRange.From60To120;

        Assert.Equal(87, display.Shown(Tempo(174))!.Bpm);
    }
}

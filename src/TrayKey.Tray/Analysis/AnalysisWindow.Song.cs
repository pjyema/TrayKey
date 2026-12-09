// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Analysis;

/// <summary>The song's own views, in three modules in the scroll viewport: <b>Song</b> (its outline with the key band under it), <b>Chords</b> (the
/// timeline, which is also the list for a screen reader, with the bars' controls in the title row) and <b>Tempo</b>. They only read the report;
/// correcting a chord and playing the song are in the other parts. <see cref="AnalysisLayout"/> places the modules and <see cref="AnalysisModule"/>
/// what is in each.</summary>
internal sealed partial class AnalysisWindow
{
    private SongReport? shownReport;       // the report the timeline last showed: drawn again, it keeps its place
    private readonly AnalysisModuleHost modulesHost = new() { Name = "AnalysisModules" };
    private readonly WaveformStrip wave = new() { Name = "AnalysisWaveform" };
    private readonly TempoLane tempoLane = new() { Name = "AnalysisTempoLane" };
    private readonly Label tempoMessage = new() { Name = "AnalysisTempoMessage", AutoSize = false, UseMnemonic = false };
    private readonly Label tempoUnsure = new() { Name = "AnalysisTempoUnsure", AutoSize = false, UseMnemonic = false };
    private SongReport? mappedReport;       // the report the tempo map was made for: it is made once, not on every drawing
    private TempoMap tempoMap = new([], Steady: false);
    private readonly ChordTimeline timeline = new() { Name = "AnalysisChordTimeline" };
    private readonly Label chordsHint = new() { Name = "AnalysisChordsHint", AutoSize = false, UseMnemonic = false };
    private readonly Label chordsExperimental = new() { Name = "AnalysisChordsExperimental", AutoSize = false, UseMnemonic = false };
    private readonly Label chordsUnsure = new() { Name = "AnalysisChordsUnsure", AutoSize = false, UseMnemonic = false };
    private readonly Label chordsMessage = new() { Name = "AnalysisChordsMessage", AutoSize = false, UseMnemonic = false };
    private AnalysisModule songModule = null!;
    private AnalysisModule chordsModule = null!;
    private AnalysisModule tempoModule = null!;
    private FlowLayoutPanel chordsControls = null!;
    private IReadOnlyList<KeySection> spellingSections = [];       // where the key changes, as the chords are spelled: the band's own list
    private bool timelineShown;       // whether the timeline has chords to show: with none the outline has nothing to frame

    internal WaveformStrip Wave => wave;

    /// <summary>Makes the three modules and their views, and wires the timeline to the window's editing.</summary>
    private void BuildModules()
    {
        Font titleFont = Own(Typeface.Strong(Typeface.Subtitle));
        chordsHint.Font = chordsExperimental.Font = chordsUnsure.Font = tempoUnsure.Font = Own(Typeface.Of(Typeface.Caption));

        songModule = new AnalysisModule("AnalysisModuleSong", titleFont);
        songModule.Add(wave);
        chordsModule = new AnalysisModule("AnalysisModuleChords", titleFont);
        chordsModule.Add(chordsMessage);
        chordsModule.Add(timeline);
        chordsModule.Add(chordsHint, Spacing.Xs);
        chordsModule.Add(chordsExperimental, Spacing.Xs);
        chordsModule.Add(chordsUnsure, Spacing.Xs);
        chordsControls = chordsModule.SetTitleControls(BuildBars());
        tempoModule = new AnalysisModule("AnalysisModuleTempo", titleFont);
        tempoModule.Add(tempoMessage);
        tempoModule.Add(tempoLane);
        tempoModule.Add(tempoUnsure, Spacing.Xs);

        modulesHost.Controls.AddRange([songModule.Card, chordsModule.Card, tempoModule.Card]);
        timeline.SeekRequested += (_, seconds) => SeekTo(seconds);
        tempoLane.SeekRequested += (_, seconds) => SeekTo(seconds);
        timeline.PlayFromRequested += (_, seconds) => PlayFrom(seconds);
        timeline.SoundingChanged += (_, _) => ShowChordsAside();
        timeline.HoveredChanged += (_, _) => ShowChordTip();
        timeline.ViewChanged += (_, _) => FrameTimelineView();
        BuildPlayback();
    }

    private IEnumerable<AnalysisModule> Modules => [songModule, chordsModule, tempoModule];

    private void ApplySongText()
    {
        songModule.SetTitle(Strings.Analysis_ModuleSong);
        wave.AccessibleName = Strings.Analysis_ModuleSong;
        chordsModule.SetTitle(Strings.Analysis_ChordsTitleExperimental);
        tempoModule.SetTitle(Strings.Analysis_ModuleTempo);
        chordsHint.Text = Strings.Analysis_ChordsHint;
        chordsExperimental.Text = Strings.Analysis_ChordsExperimental;
        chordsUnsure.Text = Strings.Analysis_ChordsUnsure;
        tempoUnsure.Text = Strings.Analysis_TempoUnsure;
        tempoMessage.Text = Strings.Analysis_NoTempo;
        ApplyBarsText();
    }

    /// <summary>The modules stand on the card colour, and so does every view in them; the transport is in the foot, on the palette's own
    /// surface.</summary>
    private void ApplySongTheme()
    {
        ThemePalette onCard = AnalysisGround.On(palette, palette.Card);
        ApplyBarsTheme();
        foreach (AnalysisModule module in Modules)
        {
            module.Card.Palette = palette;
            module.Title.ForeColor = palette.Text;
            module.Aside.ForeColor = palette.MutedText;
        }

        wave.Palette = onCard;
        transport.Palette = palette;
        tempoLane.Palette = onCard;
        timeline.Palette = onCard;
        chordsHint.ForeColor = chordsExperimental.ForeColor = chordsUnsure.ForeColor = tempoUnsure.ForeColor = palette.MutedText;
        tempoMessage.ForeColor = palette.Text;
        chordsMessage.ForeColor = palette.Text;
    }

    /// <summary>Gives the views what the report found, and shows only the modules that have something to show.</summary>
    private void RenderSong(SongReport found, MusicalKey? key, Accidentals accidentals)
    {
        bool outline = found.Waveform.Min.Length > 0;
        transport.ShowPosition(0, found.DurationSeconds);
        songModule.Visible = outline;

        // With one key section the band is the header's key: the two come from different readings and could name two keys for the same song.
        IReadOnlyList<KeySection> sections = found.KeySections.Count == 1 && key is { } headerKey
            ? [new KeySection(0, found.DurationSeconds, headerKey)]
            : found.KeySections;
        spellingSections = sections;
        wave.Set(outline ? found.Waveform : null, sections, found.DurationSeconds);
        songModule.Aside.Text = SectionsText(found.KeySections, accidentals);
        songModule.Aside.Visible = songModule.Aside.Text.Length > 0;

        RenderTempo(found);

        IReadOnlyList<ChordSegment> chords = found.Chords ?? [];
        bool any = chords.Count > 0;
        chordsMessage.Text = found.Chords is null ? Strings.Analysis_NoChordModel : Strings.Analysis_NoChordsFound;
        chordsMessage.Visible = !any;
        timelineShown = any;
        timeline.Visible = chordsHint.Visible = chordsExperimental.Visible = chordsControls.Visible = any;
        timeline.Set(chords, found.DurationSeconds, key, accidentals, keepView: ReferenceEquals(shownReport, found), sections: sections);
        shownReport = found;
        ShowChordsUnsure();
        FrameTimelineView();
        ShowChordsAside();
        chordsModule.Aside.Visible = chordsModule.Aside.Text.Length > 0;
        ShowBars();
    }

    /// <summary>Shows the line that explains a dashed block only while the timeline draws one. It returns whether that changed, since a line that
    /// appears or goes takes room or gives it back and the caller must then lay out.</summary>
    private bool ShowChordsUnsure()
    {
        bool show = timelineShown && timeline.UnsureCount > 0;
        bool changed = chordsUnsure.Visible != show;
        chordsUnsure.Visible = show;
        return changed;
    }

    /// <summary>Puts the outline's frame round the part of the song the timeline shows. It runs when that part changes and when a report is
    /// shown, and sets a rectangle and repaints its edges: no layout.</summary>
    private void FrameTimelineView()
    {
        TimelineGeometry view = timeline.Geometry;
        wave.SetView(timelineShown ? view.OffsetSeconds : 0, timelineShown ? view.OffsetSeconds + view.ViewSeconds : 0);
    }

    /// <summary>The key a chord starting at <paramref name="seconds"/> is spelled by: that of the key section it starts in (the header's key when
    /// there is one section), or the song's when there are none.</summary>
    internal MusicalKey? SpellingKeyAt(double seconds) => KeySections.KeyAt(spellingSections, seconds) ?? report?.Key?.Key;

    internal string ChordTipForTest => tips.GetToolTip(timeline) ?? string.Empty;

    /// <summary>Writes the sentence beside the Chords title, and gives it to the timeline as its description. It runs when the report, a
    /// correction or the language changes and when the sounding chord does, never on a frame: the label has the bounds the last layout gave it and
    /// an ellipsis, so a longer sentence changes no layout.</summary>
    private void ShowChordsAside()
    {
        string text = ChordsAsideText();
        chordsModule.Aside.Text = text;
        timeline.AccessibleDescription = text;
    }

    /// <summary>"Now Am, then F" while a song has a playhead on a chord, otherwise "Mostly Am, F, C, G": the chords with the most time.</summary>
    private string ChordsAsideText()
    {
        IReadOnlyList<ChordSegment> chords = report?.Chords ?? [];
        Accidentals accidentals = bindings.Settings().Accidentals;
        string NameOf(ChordSegment segment) => ChordNames.Name(segment.Chord, SpellingKeyAt(segment.StartSeconds), ascii: false, accidentals);

        int now = timeline.PlayheadSeconds >= 0 ? timeline.SoundingIndex : -1;
        if (now >= 0 && now < chords.Count)
        {
            return now + 1 < chords.Count
                ? Words.Format(Strings.Analysis_ChordsNowNext, NameOf(chords[now]), NameOf(chords[now + 1]))
                : Words.Format(Strings.Analysis_ChordsNow, NameOf(chords[now]));
        }

        // Grouped by chord, the groups come in the order each first sounds and the sort is stable, so equal times keep the song's order. The
        // totals are rounded to a hundredth of a second: sums of lengths that differ by float noise are equal.
        string[] names =
        [
            .. chords
                .Where(segment => segment.Chord is not null)
                .GroupBy(segment => segment.Chord!.Value)
                .Select(group => (First: group.First(), Seconds: Math.Round(group.Sum(segment => segment.EndSeconds - segment.StartSeconds), 2)))
                .OrderByDescending(group => group.Seconds)
                .Take(4)
                .Select(group => NameOf(group.First)),
        ];
        return names.Length == 0
            ? string.Empty
            : Words.Format(Strings.Analysis_ChordsSummary, names.Aggregate((list, next) => Words.Format(Strings.Analysis_ChordsList, list, next)));
    }

    /// <summary>The tooltip of the block under the pointer; none over the ruler or between blocks. Hiding the old one first, since a tip that is
    /// showing would keep the text of the block the pointer has left.</summary>
    private void ShowChordTip()
    {
        tips.Hide(timeline);
        tips.SetToolTip(timeline, timeline.HoveredIndex >= 0 ? timeline.TipFor(timeline.HoveredIndex) : string.Empty);
    }

    /// <summary>The tempo module: the steps in the lane and a sentence that says whether the tempo is steady, or, with no tempo to show, that there
    /// was no steady beat. The map is made once for a report.</summary>
    private void RenderTempo(SongReport found)
    {
        if (!ReferenceEquals(mappedReport, found))
        {
            mappedReport = found;
            tempoMap = found.Tempo is { } headline
                ? TempoMap.From(found.TempoCurve, headline.Bpm, found.BeatSeconds, found.DurationSeconds)
                : new TempoMap([], Steady: false);
        }

        bool any = tempoMap.Steps.Count > 0 && found.Tempo is not null;
        tempoMessage.Visible = !any;
        tempoLane.Visible = any;
        tempoUnsure.Visible = any && tempoMap.Steps.Any(step => step.Unsure);
        string sentence = tempoMap.Steady ? Strings.Analysis_TempoSteady : Strings.Analysis_TempoChanging;
        string summary = any ? Words.Format(sentence, DisplayText.Bpm(found.Tempo!)) : string.Empty;
        tempoModule.Aside.Text = summary;
        tempoModule.Aside.Visible = summary.Length > 0;
        tempoLane.Set(tempoMap, found.Tempo?.Bpm ?? 0, found.DurationSeconds, summary);
    }
}

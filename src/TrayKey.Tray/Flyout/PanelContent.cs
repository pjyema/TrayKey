// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>
/// What the panel shows for a <see cref="PanelState"/>: it fills the labels, the tiles, the notes and the track list and gives them the
/// colours of a palette. The panel makes the controls and lays them out; this holds the state and the rules for which of them show and what they say.
/// </summary>
internal sealed class PanelContent
{
    internal sealed record Parts(
        NoticeBox NoticeBox,
        Label NoticeTitle,
        Label NoticeText,
        LinkLabel NoticeLink,
        KeyTile Tile,
        KeyNameLabel KeyLabel,
        Label CertaintyLabel,
        TableLayoutPanel TempoRow,
        Label TempoLabel,
        TableLayoutPanel MixRow,
        Label MixLabel,
        ChipStrip Chips,
        Label NotesCaption,
        NotesView Notes,
        Divider TracksDivider,
        Label NowPlayingLabel,
        Label RecentCaption,
        TrackList Tracks,
        Panel TrackHost,
        Divider StatusDivider,
        Label StatusLabel);

    private readonly NoticeBox noticeBox;
    private readonly Label noticeTitle;
    private readonly Label noticeText;
    private readonly LinkLabel noticeLink;
    private readonly KeyTile tile;
    private readonly KeyNameLabel keyLabel;
    private readonly Label certaintyLabel;
    private readonly TableLayoutPanel tempoRow;
    private readonly Label tempoLabel;
    private readonly TableLayoutPanel mixRow;
    private readonly Label mixLabel;
    private readonly ChipStrip chips;
    private readonly Label notesCaption;
    private readonly NotesView notes;
    private readonly Divider tracksDivider;
    private readonly Label nowPlayingLabel;
    private readonly Label recentCaption;
    private readonly TrackList tracks;
    private readonly Panel trackHost;
    private readonly Divider statusDivider;
    private readonly Label statusLabel;

    private Font keyFont;
    private Font messageFont;
    private readonly Form host;
    private readonly Func<bool> windowsAnimates;

    private const int VisibleTrackRows = 2;

    private ThemePalette palette = WindowsTheme.Of(dark: false);
    private bool keyDimmed;

    public PanelContent(Parts parts, Font keyFont, Font messageFont, Form host, Func<bool> windowsAnimates)
    {
        noticeBox = parts.NoticeBox;
        noticeTitle = parts.NoticeTitle;
        noticeText = parts.NoticeText;
        noticeLink = parts.NoticeLink;
        tile = parts.Tile;
        keyLabel = parts.KeyLabel;
        certaintyLabel = parts.CertaintyLabel;
        tempoRow = parts.TempoRow;
        tempoLabel = parts.TempoLabel;
        mixRow = parts.MixRow;
        mixLabel = parts.MixLabel;
        chips = parts.Chips;
        notesCaption = parts.NotesCaption;
        notes = parts.Notes;
        tracksDivider = parts.TracksDivider;
        nowPlayingLabel = parts.NowPlayingLabel;
        recentCaption = parts.RecentCaption;
        tracks = parts.Tracks;
        trackHost = parts.TrackHost;
        tracks.RowsThatFit = VisibleTrackRows;
        statusDivider = parts.StatusDivider;
        statusLabel = parts.StatusLabel;
        this.keyFont = keyFont;
        this.messageFont = messageFont;
        this.host = host;
        this.windowsAnimates = windowsAnimates;
    }

    public PanelState State { get; private set; } = new();

    /// <summary>Takes the fonts <paramref name="scaled"/> makes from the two it sets on the key label, when the panel changed DPI. A font set on
    /// a control is taken to be for the DPI the control is at, so the label would go back to the size it had at the start each time it
    /// changed between a key and a message.</summary>
    public void FollowFonts(Func<Font, Font> scaled)
    {
        keyFont = scaled(keyFont);
        messageFont = scaled(messageFont);
    }

    /// <summary>A short message in the place of the status line ("Copied"), or <c>null</c> for the status itself. Set it, then
    /// <see cref="RenderStatus"/>.</summary>
    public string? Flash { get; set; }

    public bool AnimationOn => State.Animate && windowsAnimates();

    public void Apply(PanelState next)
    {
        State = next;
        ApplyNotice();
        ApplyKey();
        ApplyTempo();
        ApplyMixes();
        ApplyNotes();
        ApplyTracks();
        RenderStatus();
    }

    public void UpdatePitch(PitchProfile? pitch)
    {
        State = State with { Pitch = pitch };
        ApplyNotes();
    }

    /// <summary>Puts the colours of <paramref name="next"/> on every control here, and keeps it for the state's own colours.</summary>
    public void ApplyPalette(ThemePalette next)
    {
        palette = next;
        keyLabel.ForeColor = keyDimmed ? palette.MutedText : palette.Text;
        tempoLabel.ForeColor = IsIdle ? palette.MutedText : palette.Text;
        certaintyLabel.ForeColor = palette.MutedText;
        mixLabel.ForeColor = palette.MutedText;
        notesCaption.ForeColor = palette.MutedText;
        nowPlayingLabel.ForeColor = palette.Text;
        recentCaption.ForeColor = palette.MutedText;
        statusLabel.ForeColor = palette.MutedText;
        noticeBox.Palette = palette;
        noticeTitle.ForeColor = palette.Text;
        noticeText.ForeColor = palette.Text;
        noticeLink.LinkColor = noticeLink.ActiveLinkColor = noticeLink.VisitedLinkColor = palette.Link;

        chips.Palette = notes.Palette = tracks.Palette = palette;
        tile.Palette = palette;
        tracksDivider.Palette = statusDivider.Palette = palette;
    }

    public void ApplyAnimation()
    {
        notes.Animate = AnimationOn;
        tile.Animate = AnimationOn;
        ApplyLight();
        tile.Motion = TileMotionOf();
    }

    public void RenderStatus()
    {
        if (Flash is not null)
        {
            statusLabel.Text = Flash;
            return;
        }

        CaptureStatus capture = State.Capture;
        string text = State.Paused ? Strings.Panel_Paused
            : State.HeldForPlayback ? Strings.Panel_HeldForPlayback
            : DisplayText.ProblemText(capture.Problem) is { } problem ? problem
            : capture.IsCapturing ? Words.Format(Strings.Panel_ListeningTo, capture.DeviceName)
            : Strings.Panel_Starting;

        text = State.KeyMode switch
        {
            KeyDetectionMode.Unavailable => Words.Format(Strings.Panel_StatusKeyModelMissing, text),
            KeyDetectionMode.Basic => Words.Format(Strings.Panel_StatusBasicDetection, text),
            _ => text,
        };

        statusLabel.Text = text;
    }

    /// <summary>What pressing the notice's link does: opens the page of Windows' settings it names. Nothing when the notice has no link.</summary>
    public void OpenNoticeLink() => State.Notice?.Link?.Open();

    /// <summary>A label that wraps needs its height told to it: the box is as tall as its text at the panel's width.</summary>
    public void SizeNotice()
    {
        int width = host.ClientSize.Width - host.Padding.Horizontal - noticeBox.Padding.Horizontal;
        if (width <= 0)
        {
            return;
        }

        var proposed = new Size(width, int.MaxValue);
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        noticeTitle.Height = TextRenderer.MeasureText(noticeTitle.Text, noticeTitle.Font, proposed, Wrap).Height + host.LogicalToDeviceUnits(6);
        noticeText.Height = TextRenderer.MeasureText(noticeText.Text, noticeText.Font, proposed, Wrap).Height;
        // from the state, not the control's Visible: that reads false while the panel is not shown, and a hidden panel is laid out before it is
        noticeLink.Height = State.Notice?.Link is not null
            ? TextRenderer.MeasureText(noticeLink.Text, noticeLink.Font, proposed, Wrap).Height + noticeLink.Padding.Vertical
            : 0;
        noticeBox.Height = noticeTitle.Height + noticeText.Height + noticeLink.Height + noticeBox.Padding.Vertical;
    }

    private void ApplyNotice()
    {
        PanelNotice? notice = State.Notice;
        noticeBox.Visible = notice is not null;
        if (notice is null)
        {
            return;
        }

        noticeTitle.Text = notice.Title;
        noticeText.Text = string.Join(Environment.NewLine + Environment.NewLine, notice.Lines);
        noticeLink.Visible = notice.Link is not null;
        noticeLink.Text = notice.Link?.Text ?? string.Empty;
        noticeLink.AccessibleName = notice.Link?.Text ?? string.Empty;
        noticeBox.AccessibleName = notice.Title;
        noticeBox.AccessibleDescription = string.Join(" ", notice.Lines);
        SizeNotice();
    }

    private void ApplyLight()
    {
        tile.Follows = AnimationOn ? State.LightFollows : LightFollows.Off;
        tile.LightDelay = TimeSpan.FromMilliseconds(State.LightDelayMilliseconds);
    }

    private void ApplyKey()
    {
        ListeningReading? reading = State.Reading;
        KeyEstimate? key = reading?.Key;
        bool idle = IsIdle;
        tile.Animate = AnimationOn;      // before the tile is set, so that a new key cross-fades and a still panel does not
        ApplyLight();

        if (key is null)
        {
            tile.Set(KeyGlyphs.Idle, CamelotBadge.IdleColour, State.Notation, faded: false, accessibleName: Strings.Panel_NoKeyYet);
            keyLabel.Font = messageFont;
            keyLabel.ShowMessage(!idle ? Strings.Panel_Listening
                : State.PlayerUnheard || State.Source == AudioSource.Microphone ? Strings.Panel_NothingHeard
                : Strings.Panel_NothingPlaying);
            SetCertainty(string.Empty);
        }
        else
        {
            // While idle, keep showing the last result - dimmed - rather than blanking: "what was
            // that key?" is a question people ask right after the music stops.
            string code = DisplayText.Code(key.Key, State.Notation, State.Accidentals);
            tile.Set(code, CamelotBadge.ColourOf(key.Key), State.Notation, faded: idle || !key.IsSettled,
                accessibleName: Words.Format(Strings.Panel_KeyCode, code));
            keyLabel.Font = keyFont;
            keyLabel.ShowKey(DisplayText.Name(key.Key, State.Accidentals));
            SetCertainty(idle ? Strings.Panel_LastHeard : State.ShowCertainty ? DisplayText.Certainty(key, State.KeyMode, State.Notation,
                State.CertaintyScale, State.Accidentals) : string.Empty);
        }

        keyDimmed = idle && key is not null;
        keyLabel.ForeColor = keyDimmed ? palette.MutedText : palette.Text;
        tile.Motion = TileMotionOf();
    }

    private TileMotion TileMotionOf() => KeyTile.MotionFor(State.Paused ? null : State.Reading, AnimationOn);

    private void SetCertainty(string text)
    {
        certaintyLabel.Text = text;
        certaintyLabel.Visible = text.Length > 0;
    }

    private void ApplyTempo()
    {
        TempoEstimate? tempo = State.Reading?.Tempo;
        bool listening = !IsIdle;

        tempoRow.Visible = tempo is not null || listening;
        tempoLabel.Text = tempo is null ? Strings.Panel_NoTempo : DisplayText.Bpm(tempo);
        tempoLabel.ForeColor = IsIdle ? palette.MutedText : palette.Text;
    }

    private void ApplyMixes()
    {
        KeyEstimate? key = State.Reading?.Key;
        mixRow.Visible = key is not null;
        if (key is null)
        {
            return;
        }

        (string, Color)[] tiles = [.. KeyComparison.MixableWith(key.Key).Select(k => (DisplayText.Code(k, State.Notation, State.Accidentals),
            CamelotBadge.ColourOf(k)))];
        chips.SetChips(tiles, State.Notation, fade: IsIdle);
        chips.AccessibleName = DisplayText.MixesWith(key.Key, State.Notation, State.Accidentals);
        mixRow.PerformLayout();
    }

    private void ApplyNotes()
    {
        KeyEstimate? key = State.Reading?.Key;
        bool show = State.ShowNotes && key is not null;
        notesCaption.Visible = notes.Visible = show;
        if (!show)
        {
            return;
        }

        MusicalKey scale = key!.Key;
        notes.Animate = AnimationOn;
        notes.Set(NotesModel.Bars(State.Pitch, scale, State.Accidentals), CamelotBadge.ColourOf(scale), dim: IsIdle,
            NotesModel.Describe(State.Pitch, scale, State.Accidentals));
    }

    private void ApplyTracks()
    {
        TrackEntry? current = State.Source == AudioSource.Microphone ? null : State.NowPlaying;      // a media session says nothing of the room
        nowPlayingLabel.Visible = current is not null;
        nowPlayingLabel.Text = current is null ? string.Empty : Words.Format(Strings.Panel_NowPlaying, DisplayText.TrackName(current.Track));

        bool any = State.Recent.Count > 0;
        recentCaption.Visible = trackHost.Visible = any;
        tracksDivider.Visible = current is not null || any;
        if (any)
        {
            tracks.SetRows([.. State.Recent.Select(entry => DisplayText.TrackRowOf(entry, State.Notation, State.Accidentals))]);
            trackHost.Height = tracks.RowHeight * Math.Min(VisibleTrackRows, State.Recent.Count);
        }
    }

    private bool IsIdle => State.Paused || State.Reading is null || State.Reading.State == ListeningState.Idle;
}

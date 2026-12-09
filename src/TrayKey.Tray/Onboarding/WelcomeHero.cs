// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Onboarding;

/// <summary>
/// What page 1 shows of the music: the panel's key tile, larger, with the key's name, the tempo and how sure the app is beside it, and the
/// notes view under them. It is the panel's own parts on a frame clock of the welcome's: the clock exists only while the welcome is on page 1
/// and may move (<see cref="Run"/>), so a welcome on another page, closed or minimised has no thread, no timer and no copy of the music.
/// Nothing here lays out on a frame; a reading changes the words and the tile and nothing more.
/// </summary>
internal sealed class WelcomeHero : IDisposable
{
    internal const int TileLogicalSize = 96;
    internal const int NotesLogicalHeight = 72;

    /// <summary>What the tempo takes of the line it shares with the certainty word, which wraps in the rest.</summary>
    private const int TempoLogicalReserve = 96;

    private readonly FrameClock clock;
    private readonly PulseDriver pulseDriver;
    private readonly KeyTile tile;
    private readonly NotesView notes;
    private readonly KeyNameLabel keyLabel;
    private readonly Label tempoLabel;
    private readonly Label certaintyLabel;
    private readonly List<Font> retiredFonts = [];
    private Font keyFont = Typeface.Of(Typeface.Title, FontStyle.Bold);
    private Font messageFont = Typeface.Strong(Typeface.Subtitle);
    private readonly Font tempoFont = Typeface.Of(Typeface.Subtitle);
    private readonly Font captionFont = Typeface.Of(Typeface.Caption);

    private ListeningReading? reading;
    private KeyNotationStyle notation;
    private Accidentals accidentals;
    private KeyDetectionMode keyMode = KeyDetectionMode.Full;
    private KeyCertaintyScale? certaintyScale;
    private bool showCertainty = true;
    private LightFollows follows;
    private TimeSpan lightDelay;
    private bool running;
    private ThemePalette palette = WindowsTheme.Of(dark: false);

    /// <param name="host">The window whose visibility decides whether the clock may run.</param>
    /// <param name="contentLogicalWidth">The width the page gives its content, in logical pixels: the notes view fills it.</param>
    /// <param name="time">The clock's time: a test steps it by hand, and then no thread ticks.</param>
    /// <param name="captureTicks">The capture's clock, for the light that follows the beat; the system's unless a test gives one.</param>
    public WelcomeHero(Form host, int contentLogicalWidth, TimeProvider? time = null, Func<long>? captureTicks = null)
    {
        clock = new FrameClock(host, time);
        notes = new NotesView(clock) { Name = "HeardNotes", Size = new Size(contentLogicalWidth, NotesLogicalHeight) };
        clock.Register(notes);
        tile = new KeyTile(clock) { Name = "KeyTile", Size = new Size(TileLogicalSize, TileLogicalSize), Margin = Padding.Empty };
        pulseDriver = new PulseDriver(tile, captureTicks ?? PulseDriver.QueryPerformanceTicks);
        clock.Register(pulseDriver);        // before the tile: it hands the tile the pulse that the same frame draws
        clock.Register(tile);

        int textWidth = contentLogicalWidth - TileLogicalSize - Spacing.L;
        keyLabel = new KeyNameLabel
        {
            Name = "KeyName",
            AutoSize = true,
            Font = keyFont,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, Spacing.Xs),
            UseMnemonic = false,
            MaximumSize = new Size(textWidth, 0),
        };
        tempoLabel = NewLabel("HeardTempo", tempoFont, textWidth, new Padding(0, 0, Spacing.S, 0));
        certaintyLabel = NewLabel("HeardCertainty", captionFont, textWidth - TempoLogicalReserve, new Padding(0, 0, 0, Spacing.Xs));

        // The tempo and how sure the app is share a line under the key's name, so that what the words take is never more than the tile's own
        // height: the page is as tall with a key as with none, and the window, which is one size, never has to grow.
        var tempoRow = new TableLayoutPanel
        {
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
            BackColor = Color.Transparent,
        };
        tempoRow.Controls.Add(tempoLabel, 0, 0);
        tempoRow.Controls.Add(certaintyLabel, 1, 0);
        var words = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(Spacing.L, 0, 0, 0),
            BackColor = Color.Transparent,
        };
        words.Controls.Add(keyLabel);
        words.Controls.Add(tempoRow);

        var header = new TableLayoutPanel
        {
            Name = "HeardHeader",
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
            BackColor = Color.Transparent,
        };
        header.Controls.Add(tile, 0, 0);
        header.Controls.Add(words, 1, 0);
        Header = header;
        notes.Margin = Padding.Empty;
        ApplyText();
    }

    /// <summary>The tile and the words beside it, for the page to lay out.</summary>
    public Control Header { get; }

    public NotesView Notes => notes;

    public KeyTile Tile => tile;

    /// <summary>The welcome's own animation clock: it runs only while the hero is <see cref="Run">running</see> and something moves.</summary>
    public FrameClock Clock => clock;

    /// <summary>Takes the colours of <paramref name="next"/>: the tile and the notes view paint from it, and the words follow.</summary>
    public void UsePalette(ThemePalette next)
    {
        palette = next;

        // The tile and the notes paint the palette's surface behind themselves, and they stand on the welcome's card.
        ThemePalette onCard = next with { Surface = next.Card };
        tile.Palette = onCard;
        notes.Palette = onCard;
        keyLabel.ForeColor = next.Text;
        tempoLabel.ForeColor = next.Text;
        certaintyLabel.ForeColor = next.MutedText;
        Render();       // the notes view's colour with no key is the highlight
    }

    /// <summary>Takes what the app knows and the person has chosen that the hero shows: the notation, whether to say how sure, what the light
    /// follows, and the scale the certainty is read on (the light's delay comes through <see cref="UseLightDelay"/>).</summary>
    public void Apply(WelcomeFacts facts, TraySettings settings)
    {
        keyMode = facts.KeyModelPresent ? KeyDetectionMode.Full : KeyDetectionMode.Basic;
        certaintyScale = facts.CertaintyScale;
        notation = settings.Notation;
        accidentals = settings.Accidentals;
        showCertainty = settings.ShowCertainty;
        follows = settings.LightFollows;
        Render();
    }

    /// <summary>How long the light is held back now.</summary>
    internal TimeSpan LightDelay => lightDelay;

    /// <summary>How long the light is held back: what the app works out from the setting, the output and the source, not a setting.</summary>
    public void UseLightDelay(int milliseconds) => lightDelay = TimeSpan.FromMilliseconds(milliseconds);

    /// <summary>Shows a reading as the tray's icon does: the key and tempo of one that says music plays or has just stopped, and nothing for
    /// one that says nothing plays, so a held key does not look live.</summary>
    public void Show(ListeningReading? latest)
    {
        reading = latest;
        Render();
    }

    /// <summary>The words that do not come with a reading, and the words that do, again.</summary>
    public void ApplyText()
    {
        notes.ApplyText();
        Render();
    }

    /// <summary>Whether the hero may move: the welcome is on page 1, on screen, and the person and Windows allow motion. Off, the views stop,
    /// forget what they were following and land where they are; the clock stops with them. On, the tile and the bars start from the reading
    /// they hold.</summary>
    public void Run(bool on)
    {
        if (running == on)
        {
            return;
        }

        running = on;
        if (!on)
        {
            clock.Stop();
            notes.PanelHidden();
            tile.PanelHidden();
        }

        Render();
    }

    /// <summary>The notes of the last three seconds, five times a second, or none. Taken only while the hero runs.</summary>
    public void ShowLiveNotes(PitchProfile? live)
    {
        if (running)
        {
            notes.SetLive(live);
        }
    }

    /// <summary>The pulse the tile's light follows, or <c>null</c> for none: the tray gives one only while the hero runs and the light is
    /// on.</summary>
    public void UsePulse(LivePulse? pulse) => pulseDriver.Pulse = pulse;

    /// <summary>The key's name changes font between a key and a message, and a font set on a control is taken to be for the DPI the control is
    /// at: after a change of DPI the two are made again at the new size. The old ones are kept until the hero goes, as WinForms may still hold
    /// them.</summary>
    internal void FollowFonts(float factor)
    {
        bool showingMessage = ReferenceEquals(keyLabel.Font, messageFont);
        retiredFonts.Add(keyFont);
        retiredFonts.Add(messageFont);
        keyFont = DpiFonts.Scaled(keyFont, factor);
        messageFont = DpiFonts.Scaled(messageFont, factor);
        keyLabel.Font = showingMessage ? messageFont : keyFont;
    }

    public void Dispose()
    {
        clock.Dispose();
        keyFont.Dispose();
        messageFont.Dispose();
        foreach (Font font in retiredFonts)
        {
            font.Dispose();
        }

        tempoFont.Dispose();
        captionFont.Dispose();
    }

    private static Label NewLabel(string name, Font font, int maximumWidth, Padding margin) => new()
    {
        Name = name,
        AutoSize = true,
        Font = font,
        Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
        Margin = margin,
        UseMnemonic = false,
        MaximumSize = new Size(maximumWidth, 0),
    };

    private void Render()
    {
        bool heard = reading is { State: ListeningState.Listening or ListeningState.Quiet };
        KeyEstimate? key = heard ? reading!.Key : null;
        TempoEstimate? tempo = heard ? reading!.Tempo : null;

        tile.Animate = running;      // before the tile is set, so that a new key cross-fades and a still welcome does not
        tile.Follows = running ? follows : LightFollows.Off;
        tile.LightDelay = lightDelay;
        if (key is null)
        {
            tile.Set(KeyGlyphs.Idle, CamelotBadge.IdleColour, notation, faded: false, Strings.Panel_NoKeyYet);
            keyLabel.Font = messageFont;
            keyLabel.ShowMessage(reading?.State == ListeningState.Buffering ? WelcomeContent.Listening : WelcomeContent.NothingPlaying);
        }
        else
        {
            string code = DisplayText.Code(key.Key, notation, accidentals);
            tile.Set(code, CamelotBadge.ColourOf(key.Key), notation, faded: !key.IsSettled, Words.Format(Strings.Panel_KeyCode, code));
            keyLabel.Font = keyFont;
            keyLabel.ShowKey(DisplayText.Name(key.Key, accidentals));
        }

        tile.Motion = KeyTile.MotionFor(reading, running);

        tempoLabel.Text = tempo is null ? string.Empty : DisplayText.Bpm(tempo);
        tempoLabel.Visible = tempoLabel.Text.Length > 0;
        certaintyLabel.Text = key is not null && showCertainty
            ? DisplayText.Certainty(key, keyMode, notation, certaintyScale, accidentals)
            : string.Empty;
        certaintyLabel.Visible = certaintyLabel.Text.Length > 0;

        notes.Animate = running;
        notes.Set(NotesModel.Bars(null, key?.Key, accidentals), key is null ? palette.Accent : CamelotBadge.ColourOf(key.Key), dim: key is null,
            NotesModel.Describe(null, key?.Key, accidentals));
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Analysis;

/// <summary>Play or pause, back five seconds, forward five seconds, and where the song is of how long it is. It only says what the person pressed
/// (<see cref="PlayPauseRequested"/>, <see cref="SkipRequested"/>); the window drives the player. Painted from the palette it is given.</summary>
internal sealed class TransportBar : FlowLayoutPanel
{
    internal const double SkipSeconds = 5;

    private static readonly string PlayGlyph = "";
    private static readonly string PauseGlyph = "";
    private static readonly string RewindGlyph = "";
    private static readonly string FastForwardGlyph = "";

    private static readonly string MutedGlyph = "";
    private static readonly string LowGlyph = "";
    private static readonly string HighGlyph = "";

    private readonly IconButton back = new(RewindGlyph) { Name = "TransportBack" };
    private readonly IconButton playPause = new(PlayGlyph) { Name = "TransportPlay" };
    private readonly IconButton forward = new(FastForwardGlyph) { Name = "TransportForward" };
    private readonly IconButton mute = new(HighGlyph) { Name = "TransportMute" };
    private readonly VolumeSlider volume = new() { Name = "TransportVolume" };
    private readonly Label position = new() { Name = "TransportPosition", AutoSize = true, UseMnemonic = false };
    private bool playing;
    private bool muted;

    public TransportBar()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = false;
        // The first button's edge is the foot's first control, which stands on the window's side margin.
        back.Margin = new Padding(0, back.Margin.Top, back.Margin.Right, back.Margin.Bottom);
        position.Margin = new Padding(Spacing.M, Spacing.S, 0, 0);
        mute.Margin = new Padding(Spacing.S, mute.Margin.Top, mute.Margin.Right, mute.Margin.Bottom);
        Controls.AddRange([back, playPause, forward, position, mute, volume]);
        mute.Click += (_, _) => MuteRequested?.Invoke(this, EventArgs.Empty);
        back.Click += (_, _) => SkipRequested?.Invoke(this, -SkipSeconds);
        forward.Click += (_, _) => SkipRequested?.Invoke(this, SkipSeconds);
        playPause.Click += (_, _) => PlayPauseRequested?.Invoke(this, EventArgs.Empty);
        ApplyText();
    }

    public event EventHandler? PlayPauseRequested;

    public event EventHandler<double>? SkipRequested;

    /// <summary>The person pressed the speaker button.</summary>
    public event EventHandler? MuteRequested;

    internal IconButton BackButton => back;

    internal IconButton PlayPauseButton => playPause;

    internal IconButton ForwardButton => forward;

    internal IconButton MuteButton => mute;

    internal VolumeSlider VolumeSlider => volume;

    internal string PositionText => position.Text;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ThemePalette Palette
    {
        set
        {
            foreach (IconButton button in new[] { back, playPause, forward, mute })
            {
                button.Palette = value;
            }

            volume.Palette = value;
            position.ForeColor = value.Text;
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsPlaying
    {
        get => playing;
        set
        {
            playing = value;
            playPause.Text = value ? PauseGlyph : PlayGlyph;
            playPause.AccessibleName = value ? Strings.Analysis_Pause : Strings.Analysis_Play;
        }
    }

    public void ApplyText()
    {
        back.AccessibleName = Strings.Analysis_Back5;
        forward.AccessibleName = Strings.Analysis_Forward5;
        playPause.AccessibleName = playing ? Strings.Analysis_Pause : Strings.Analysis_Play;
        AccessibleName = Strings.Analysis_Transport;
        volume.AccessibleName = Strings.Analysis_Volume;
        mute.AccessibleName = muted ? Strings.Analysis_Unmute : Strings.Analysis_Mute;
    }

    /// <summary>Shows the volume: the slider keeps the percentage whatever the sound is, and the speaker shows what is heard.</summary>
    public void ShowVolume(int percent, bool isMuted)
    {
        muted = isMuted;
        volume.Value = percent;
        mute.Text = isMuted || percent == 0 ? MutedGlyph : percent < 50 ? LowGlyph : HighGlyph;
        mute.AccessibleName = muted ? Strings.Analysis_Unmute : Strings.Analysis_Mute;
    }

    /// <summary>"1:05 / 4:34".</summary>
    public void ShowPosition(double seconds, double length) =>
        position.Text = Words.Format(Strings.Analysis_PlaybackPosition, AnalysisWindow.TimeText(seconds), AnalysisWindow.TimeText(length));
}

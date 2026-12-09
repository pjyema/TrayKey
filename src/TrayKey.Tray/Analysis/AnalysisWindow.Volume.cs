// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <content>The song's volume: the slider and the speaker button in the foot, and the keys Up, Down and M. The slider's percentage is remembered
/// (a setting); mute is not, and silences the output without moving the slider. Moving the slider brings the sound back.</content>
internal sealed partial class AnalysisWindow
{
    private const int VolumeStep = 5;

    private int volume = 100;
    private bool muted;

    internal bool IsMuted => muted;

    private void BuildVolume()
    {
        volume = Math.Clamp(bindings.Settings().PlaybackVolume, 0, 100);
        transport.ShowVolume(volume, muted);
        transport.VolumeSlider.ValueChanged += (_, _) => SetVolume(transport.VolumeSlider.Value);
        transport.VolumeSlider.Committed += (_, _) => RememberVolume();
        transport.MuteRequested += (_, _) => ToggleMute();
    }

    /// <summary>Sets the volume to <paramref name="percent"/>, which brings the sound back if it was muted; <paramref name="commit"/> keeps it as
    /// the person's choice (a drag keeps it when it ends, not at every step).</summary>
    internal void SetVolume(int percent, bool commit = false)
    {
        volume = Math.Clamp(percent, 0, 100);
        muted = false;
        ApplyVolume();
        if (commit)
        {
            RememberVolume();
        }
    }

    internal void ToggleMute()
    {
        muted = !muted;
        ApplyVolume();
    }

    private void NudgeVolume(int by) => SetVolume(volume + by, commit: true);

    private void RememberVolume()
    {
        int percent = volume;
        bindings.Change(settings => settings with { PlaybackVolume = percent });
    }

    /// <summary>The player and the foot show the volume and the mute as they are.</summary>
    private void ApplyVolume()
    {
        if (player is not null)
        {
            player.Volume = muted ? 0 : volume / 100.0;
        }

        transport.ShowVolume(volume, muted);
        tips.SetToolTip(transport.MuteButton, transport.MuteButton.AccessibleName ?? string.Empty);
    }
}

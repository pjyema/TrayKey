// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.App;

/// <summary>What happens to the app's memory of the music when it starts listening to something else. Going to the microphone ends the track
/// a media session announced (it says what the PC plays, not what the room hears), so the track is filed, and a player that played unheard
/// is no longer news. Going back to this PC's sound touches none of that: the media sessions
/// announce the track again. The source is never stored: the app always starts on this PC.</summary>
internal sealed class SourceSwitch(ListenerHost listener, TrackHistory history, IDiagnosticLog log)
{
    /// <summary>Listens through the microphone if it is not what is listened to, and to this PC's sound if it is. <paramref name="forgetUnheard"/>
    /// is called when the microphone takes over, for the app to drop its note of a player that plays unheard.</summary>
    /// <returns>What is listened to now.</returns>
    public async Task<AudioSource> ToggleAsync(Action forgetUnheard)
    {
        ArgumentNullException.ThrowIfNull(forgetUnheard);
        AudioSource target = listener.Source == AudioSource.Microphone ? AudioSource.ThisPc : AudioSource.Microphone;
        if (target == AudioSource.Microphone)
        {
            history.TrackChanged(null);
            forgetUnheard();
        }

        log.Record("app", target == AudioSource.Microphone ? "listening through the microphone" : "listening to this PC again");
        await listener.SetSourceAsync(target);
        return target;
    }
}

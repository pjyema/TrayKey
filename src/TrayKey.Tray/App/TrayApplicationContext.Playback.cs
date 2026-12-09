// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>Pausing listening, by the person and for a song that plays in the analysis window. The two are kept apart: a person's Pause is never
/// undone by a song ending, and a song never leaves listening running when the person has paused.</summary>
internal sealed partial class TrayApplicationContext
{
    private PlaybackHold? hold;

    private PlaybackHold Hold => hold ??= new PlaybackHold(listener.PauseAsync, listener.StartAsync, () => paused);

    /// <summary>The window started or stopped playing a song (stopping covers its end, closing the window and opening another song).</summary>
    private async void OnPlayingChanged(object? sender, bool playing)
    {
        try
        {
            await (playing ? Hold.HoldAsync() : Hold.ReleaseAsync());
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log.Record("app", "could not hold or release listening for playback", exception);
        }
        finally
        {
            Refresh();
        }
    }

    private async Task TogglePauseAsync()
    {
        menu.Pause.Enabled = false;
        try
        {
            if (paused)
            {
                paused = false;
                log.Record("app", "listening resumed");

                // While a song plays the listener stays down: the hold starts it when the song stops, as the person has not paused.
                if (hold?.Held != true)
                {
                    await listener.StartAsync();
                }
            }
            else
            {
                paused = true;
                log.Record("app", "listening paused");
                await listener.PauseAsync();
            }
        }
        finally
        {
            menu.ShowPaused(paused);
            menu.Pause.Enabled = true;
            Refresh();
        }
    }
}

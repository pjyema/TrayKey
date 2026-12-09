// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>Listening waits while a song plays in the analysis window: the PC's sound would otherwise be the song the person is looking at, read
/// again as if it were a track. It is separate from the person's own Pause, which it never touches: playing holds listening unless the person
/// has already paused it, and the end of playback, a pause, closing the window or another song lets it go again unless the person has paused
/// meanwhile. The actions are given, so the order of every case is tested without a listener.</summary>
internal sealed class PlaybackHold(Func<Task> pauseListening, Func<Task> startListening, Func<bool> personPaused) : IDisposable
{
    /// <summary>Whether a song is playing and listening is being held for it.</summary>
    public bool Held { get; private set; }

    private readonly SemaphoreSlim turn = new(1, 1);

    /// <summary>A song started playing: hold listening, unless the person has paused it already. The actions run one at a time and each looks at
    /// what is wanted when its turn comes, so a play and a pause in quick succession cannot leave listening in the wrong state: the listener's own
    /// start and pause are not safe to overlap.</summary>
    public async Task HoldAsync()
    {
        if (Held)
        {
            return;
        }

        Held = true;
        await turn.WaitAsync().ConfigureAwait(true);
        try
        {
            if (Held && !personPaused())
            {
                await pauseListening().ConfigureAwait(true);
            }
        }
        finally
        {
            _ = turn.Release();
        }
    }

    /// <summary>The song stopped playing (paused, ended, the window closed or another song opened): listen again, unless the person paused.</summary>
    public async Task ReleaseAsync()
    {
        if (!Held)
        {
            return;
        }

        Held = false;
        await turn.WaitAsync().ConfigureAwait(true);
        try
        {
            if (!Held && !personPaused())
            {
                await startListening().ConfigureAwait(true);
            }
        }
        finally
        {
            _ = turn.Release();
        }
    }

    public void Dispose() => turn.Dispose();
}

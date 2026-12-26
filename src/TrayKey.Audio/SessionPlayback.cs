// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>What is known of whether one media session plays, and so how rarely its player has to be asked.</summary>
/// <remarks>
/// Asking is dangerous. Windows' <c>GetPlaybackInfo</c> reads the session's cached object without a lock, while the update that replaces it
/// releases the old one on another thread. A call that meets an update is handed an object that has already been freed, and releasing that
/// later corrupts the heap: the process ends with nothing to catch. Windows runs one session's updates one at a time and raises
/// <c>PlaybackInfoChanged</c> from inside the update, so a call made inside that handler cannot meet one. That call is <see cref="Announced"/>.
/// Everything else reads <see cref="IsPlaying"/>, which asks nothing. A player that has said nothing since it was subscribed to is asked
/// directly, by <see cref="AskIfSilent"/>, and nothing protects that one call.
/// </remarks>
/// <param name="ask">Asks the player whether it plays. May throw: a session can vanish.</param>
/// <param name="playing">What was last known of the same player, kept until it is heard from again.</param>
internal sealed class SessionPlayback(Func<bool> ask, bool playing = false)
{
    private readonly Lock gate = new();
    private bool isPlaying = playing;
    private bool announced;
    private bool answered;

    public bool IsPlaying
    {
        get
        {
            lock (gate)
            {
                return isPlaying;
            }
        }
    }

    /// <summary>Whether the player has been heard from, so that <see cref="AskIfSilent"/> has nothing left to do.</summary>
    public bool Answered
    {
        get
        {
            lock (gate)
            {
                return answered;
            }
        }
    }

    /// <summary>The player announced a change of its playback. Call this only from inside that event's handler.</summary>
    public void Announced() => Store(fromHandler: true);

    /// <summary>Asks a player that has not been heard from. It is asked again next time if it could not answer.</summary>
    public void AskIfSilent()
    {
        if (!Answered)
        {
            Store(fromHandler: false);
        }
    }

    private void Store(bool fromHandler)
    {
        bool now;
        try
        {
            now = ask();
        }
        catch (Exception)
        {
            return;
        }

        lock (gate)
        {
            // An announcement that arrived while a direct question was being answered is the newer of the two.
            if (!fromHandler && announced)
            {
                return;
            }

            isPlaying = now;
            announced |= fromHandler;
            answered = true;
        }
    }
}

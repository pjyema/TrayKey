// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Playback;

/// <summary>Plays one audio file to Windows' default output, so a person can hear the song they are looking at. A host drives it (the analysis
/// window's transport bar) and reads <see cref="Position"/> to move a playhead; tests use a fake, so no sound device is needed. Not thread-safe:
/// call it from the UI thread.</summary>
public interface IFilePlayback : IDisposable
{
    /// <summary>Raised when the song plays to its end, or the output stops by itself (a device lost, an error): the player is then stopped and
    /// <see cref="IsPlaying"/> is false. May be raised from a thread of the audio stack.</summary>
    event EventHandler? PlaybackEnded;

    /// <summary>Where the song is, in seconds from its start.</summary>
    double Position { get; }

    /// <summary>The length of the song, in seconds; 0 before <see cref="Open"/>.</summary>
    double Duration { get; }

    bool IsPlaying { get; }

    /// <summary>How loud the song is, from 0 (silent) to 1 (as recorded). It can be set at any time and a song opened later keeps it.</summary>
    double Volume { get; set; }

    /// <summary>Opens <paramref name="path"/> at its start, replacing any song before it. Throws if Windows cannot read it.</summary>
    void Open(string path);

    void Play();

    void Pause();

    /// <summary>Moves to <paramref name="seconds"/>, kept inside the song; playing or paused stays as it was.</summary>
    void Seek(double seconds);
}

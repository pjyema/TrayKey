// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Flyout;

/// <summary>Everything the panel draws, in one value: the panel holds no state of its own beyond what is on screen, so the app hands it a new one
/// on every change and the snapshot tool can pose any state it likes. Readings and tracks arrive already as they are to be shown (the
/// tempo folded into the chosen BPM range), which is the app's business.</summary>
internal sealed record PanelState
{
    public ListeningReading? Reading { get; init; }

    public CaptureStatus Capture { get; init; } = new(false, null, CaptureProblem.None);

    public bool Paused { get; init; }

    /// <summary>A song is playing in the analysis window and listening waits for it (the person has not paused it).</summary>
    public bool HeldForPlayback { get; init; }

    /// <summary>What is listened to: this PC's sound, or the microphone. The toggle in the footer follows it.</summary>
    public AudioSource Source { get; init; } = AudioSource.ThisPc;

    public KeyDetectionMode KeyMode { get; init; } = KeyDetectionMode.Full;

    public KeyCertaintyScale CertaintyScale { get; init; } = KeyCertaintyScale.Fused;

    public KeyNotationStyle Notation { get; init; } = KeyNotationStyle.Musical;

    public Accidentals Accidentals { get; init; } = Accidentals.Automatic;

    public bool ShowCertainty { get; init; } = true;

    public bool ShowNotes { get; init; } = true;

    /// <summary>Whether the panel may move: the person's setting and Windows' own switch both allow it. Off here, so a state posed by a
    /// test or the snapshot tool is a still one.</summary>
    public bool Animate { get; init; }

    /// <summary>What the key tile's light follows while it moves (the person's setting). Off here, so a posed state is the plain tile; it
    /// means nothing while <see cref="Animate"/> is off.</summary>
    public LightFollows LightFollows { get; init; } = LightFollows.Off;

    public int LightDelayMilliseconds { get; init; }

    public PitchProfile? Pitch { get; init; }

    public TrackEntry? NowPlaying { get; init; }

    /// <summary>A player says it is playing and nothing is heard: the panel says so instead of "Nothing playing".</summary>
    public bool PlayerUnheard { get; init; }

    public IReadOnlyList<TrackEntry> Recent { get; init; } = [];

    public PanelNotice? Notice { get; init; }
}

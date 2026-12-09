// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Playback;
using TrayKey.Core.Song;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;

namespace TrayKey.Tray.Analysis;

/// <summary>Playing the song in the window: the transport bar drives an <see cref="IFilePlayback"/>, and the waveform's playhead, the chord that
/// sounds and the notes follow its position. Nothing runs while the song is paused or the window is hidden or minimised.</summary>
internal sealed partial class AnalysisWindow
{
    /// <summary>Milliseconds between two steps of the playhead when the frame clock may not run.</summary>
    internal const int TimerMilliseconds = 200;

    private readonly TransportBar transport = new() { Name = "AnalysisTransport" };
    private IFilePlayback? player;
    private string filePath = string.Empty;
    private bool playing;
    private System.Windows.Forms.Timer? followTimer;
    private bool stepperRegistered;
    private PitchProfile? shownProfile;     // the notes on screen: they change every 0.2 s, not every frame
    private bool notesShown;
    private SongPulse? songPulse;       // the beats and loudness of the report on screen, as the tile's light reads them
    private SongReport? pulseReport;
    private long seeks;                 // counted so that the light starts over after a seek

    /// <summary>A song started or stopped playing: the tray holds listening. Stopping covers the end, another song and closing.</summary>
    public event EventHandler<bool>? PlayingChanged;

    internal bool IsPlaying => playing;

    internal TransportBar Transport => transport;

    /// <summary>What moves the playhead: a pure function of whether a song plays, the window is on screen and motion is allowed.</summary>
    internal static PlaybackFollow FollowFor(bool isPlaying, bool onScreen, bool motionAllowed) =>
        !isPlaying || !onScreen ? PlaybackFollow.None : motionAllowed ? PlaybackFollow.Clock : PlaybackFollow.Timer;

    internal PlaybackFollow Following { get; private set; }

    private bool OnScreen => Visible && WindowState != FormWindowState.Minimized;

    private void BuildPlayback()
    {
        transport.PlayPauseRequested += (_, _) => TogglePlayback();
        transport.SkipRequested += (_, seconds) => Skip(seconds);
        wave.SeekRequested += (_, seconds) => SeekTo(seconds);
    }

    /// <summary>Plays the song, or pauses it; at the end it starts again from the beginning.</summary>
    internal void TogglePlayback()
    {
        if (report is null || filePath.Length == 0)
        {
            return;
        }

        if (playing)
        {
            StopPlaying();
            return;
        }

        if (!EnsurePlayer())
        {
            return;
        }

        if (player!.Position >= player.Duration - 0.05)
        {
            player.Seek(0);
        }

        player.Play();
        SetPlaying(true);
        UpdateFollow();
        ShowPlayhead();
    }

    private bool EnsurePlayer()
    {
        if (player is not null)
        {
            return true;
        }

        try
        {
            player = bindings.NewPlayer();
            player.Open(filePath);
            ApplyVolume();
            player.PlaybackEnded += (_, _) => UiThread.Post(this, EndPlayback);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            bindings.Log("analysis", "could not play the song: " + exception.GetType().Name);
            DropPlayer();
            return false;
        }
    }

    internal void Skip(double seconds)
    {
        if (report is not null && EnsurePlayer())
        {
            SeekTo(player!.Position + seconds);
        }
    }

    /// <summary>Goes to the end of the song, where playback stops: a press of Play then starts it again from the beginning.</summary>
    internal void SeekToEnd()
    {
        if (report is null)
        {
            return;
        }

        SeekTo(report.DurationSeconds);
        if (playing)
        {
            StopPlaying();
        }
    }

    internal void SeekTo(double seconds)
    {
        if (report is null || !EnsurePlayer())
        {
            return;
        }

        player!.Seek(Math.Clamp(seconds, 0, report.DurationSeconds));
        seeks++;
        ShowPlayhead();
        timeline.RevealPlayhead();      // after the playhead has moved: a person who scrolled the chords away sees where the song went
    }

    /// <summary>Plays the song from <paramref name="seconds"/>, starting it if it was paused. Opening the player resets its position, so the seek
    /// comes after the start.</summary>
    internal void PlayFrom(double seconds)
    {
        if (!playing)
        {
            TogglePlayback();
            if (!playing)
            {
                return;       // the song could not be played: the player's problem is already logged
            }
        }

        SeekTo(seconds);
    }

    /// <summary>The song reached its end (or the output stopped by itself): the same as a pause, with the playhead left at the end.</summary>
    private void EndPlayback()
    {
        if (playing)
        {
            StopPlaying();
        }
    }

    private void StopPlaying()
    {
        player?.Pause();
        SetPlaying(false);
        UpdateFollow();
        ShowPlayhead();
    }

    /// <summary>Lets the player go (a new song, a problem, closing): nothing keeps playing, and listening is released.</summary>
    private void DropPlayer()
    {
        player?.Dispose();
        player = null;
        SetPlaying(false);
        UpdateFollow();
        wave.PlayheadSeconds = -1;
        timeline.PlayheadSeconds = -1;
        tempoLane.PlayheadSeconds = -1;
        notesShown = false;
        transport.ShowPosition(0, report?.DurationSeconds ?? 0);
    }

    private void SetPlaying(bool value)
    {
        if (playing == value)
        {
            return;
        }

        playing = value;
        transport.IsPlaying = value;
        UpdateMotion();         // the tile turns and follows the beat while a song plays
        PlayingChanged?.Invoke(this, value);
    }

    /// <summary>Chooses what moves the playhead and starts or stops it, so that nothing runs while paused, hidden or minimised.</summary>
    internal void UpdateFollow()
    {
        bool motion = built && bindings.Settings().AnimatePanel && windowsAnimates;
        Following = FollowFor(playing, OnScreen, motion);
        followTimer?.Stop();
        if (Following == PlaybackFollow.Clock)
        {
            if (!stepperRegistered)
            {
                clock.Register(new PlaybackStepper(StepPlayhead));
                stepperRegistered = true;
            }

            clock.Wake();
        }
        else if (Following == PlaybackFollow.Timer)
        {
            followTimer ??= MakeTimer();
            followTimer.Start();
        }
    }

    private System.Windows.Forms.Timer MakeTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = TimerMilliseconds };
        timer.Tick += (_, _) => StepPlayhead();
        return timer;
    }

    /// <summary>One step of the playhead; true while the song still plays, so the frame clock goes on.</summary>
    internal bool StepPlayhead()
    {
        if (!playing)
        {
            return false;
        }

        ShowPlayhead();
        return true;
    }

    /// <summary>Puts the playhead, the sounding chord, the notes and the time where the player is.</summary>
    internal void ShowPlayhead()
    {
        if (player is null || report is null)
        {
            return;
        }

        double at = player.Position;
        wave.PlayheadSeconds = at;
        timeline.PlayheadSeconds = at;
        tempoLane.PlayheadSeconds = at;
        transport.ShowPosition(at, report.DurationSeconds);
        PitchProfile? profile = report.Notes.At(at);
        if (!notesShown || !ReferenceEquals(profile, shownProfile))
        {
            shownProfile = profile;
            notesShown = true;
            ShowNotesAt(at);
        }
    }

    private void ShowNotesAt(double seconds)
    {
        if (report is null)
        {
            return;
        }

        Accidentals accidentals = bindings.Settings().Accidentals;
        PitchProfile? profile = report.Notes.At(seconds);
        MusicalKey? key = report.Key?.Key;
        Color highlight = key is null ? palette.Accent : Styling.CamelotBadge.ColourOf(key.Value);
        notes.Set(NotesModel.Bars(profile, key, accidentals), highlight, dim: profile is null, NotesModel.Describe(profile, key, accidentals));
    }

    /// <summary>The timeline, for a picture of it.</summary>
    internal ChordTimeline TimelineForPicture => timeline;

    /// <summary>Shows the window as it looks while a song plays at <paramref name="seconds"/>, with no player: the pictures (<c>--snapshots</c>)
    /// have no sound device.</summary>
    internal void ShowPlayingForPicture(double seconds)
    {
        transport.IsPlaying = true;
        wave.PlayheadSeconds = seconds;
        timeline.PlayheadSeconds = seconds;
        tempoLane.PlayheadSeconds = seconds;
        transport.ShowPosition(seconds, report?.DurationSeconds ?? 0);
        ShowNotesAt(seconds);
        notesShown = false;
        scroller.Offset = int.MaxValue;
    }

    /// <summary>A song is shown or gone: the player ends with the report it played.</summary>
    private void ResetPlayback(string? path)
    {
        filePath = path ?? string.Empty;
        if (player is not null || playing)
        {
            DropPlayer();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DropPlayer();
        followTimer?.Dispose();
        followTimer = null;
        elapsedTimer?.Stop();
        base.OnFormClosed(e);
    }

    private sealed class PlaybackStepper(Func<bool> step) : IAnimated
    {
        public bool Step(TimeSpan now) => step();
    }
}

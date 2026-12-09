// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TestSupport;

/// <summary>A player with no sound: it plays when told to, moves when a test advances it and ends when a test says so.</summary>
internal sealed class FakeFilePlayback : IFilePlayback
{
    public event EventHandler? PlaybackEnded;

    public double Position { get; private set; }

    public double Duration { get; set; } = 180;

    public bool IsPlaying { get; private set; }

    public double Volume { get; set; } = 1;

    public bool Disposed { get; private set; }

    public string? Path { get; private set; }

    public void Open(string path)
    {
        Path = path;
        Position = 0;
        IsPlaying = false;
    }

    public void Play() => IsPlaying = true;

    public void Pause() => IsPlaying = false;

    public void Seek(double seconds) => Position = Math.Clamp(seconds, 0, Duration);

    /// <summary>Time passes while playing.</summary>
    public void Advance(double seconds)
    {
        if (IsPlaying)
        {
            Position = Math.Min(Duration, Position + seconds);
        }
    }

    /// <summary>The song reaches its end (or the device is lost).</summary>
    public void End()
    {
        IsPlaying = false;
        PlaybackEnded?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => Disposed = true;
}

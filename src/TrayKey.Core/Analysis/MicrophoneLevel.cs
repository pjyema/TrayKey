// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>
/// The stage between a microphone and the <see cref="Buffers.ListeningBuffer"/>: it gates what is not sound and brings sound to a music level. The
/// key models lose accuracy on quiet input, the buffer's -60 dBFS silence rule would take a far speaker for silence, and a raw microphone in a
/// quiet room sits near -80 dBFS, so nothing below the gate reaches the buffer and what does is amplified towards
/// <see cref="MicrophoneLevelOptions.TargetDb"/>. Pure and not thread-safe: one per session.
/// </summary>
/// <remarks>
/// It works in fixed 10 ms frames whatever block sizes it is given (a remainder is carried to the next call), so its output does not depend on
/// how the audio is split. A frame is <i>active</i> when its RMS is at least the gate; <i>music</i> is an active frame within the hangover.
/// The level is the power average of the active frames (a time constant), and the gain, in dB, moves towards what brings that level to the
/// target (never below 0 dB, never above the most), at a limited speed, only while there is music: the next song starts at the last gain. The
/// output is the frame times the gain while there is music and zeros otherwise, which the buffer's own silence rule sees as silence, so a
/// quiet room says "nothing heard" as the PC's sound does. A frame is active only if it is above the gate and something stands clearly above
/// the room's own sound (<see cref="RoomFloor"/>), so a fan or a room's hiss, which no fixed gate can tell from quiet music, is silence; and
/// unless it follows music, only once that has lasted <see cref="MicrophoneLevelOptions.SustainSeconds"/>, so a voice, a door or a dish is too.
/// </remarks>
public sealed class MicrophoneLevel
{
    private readonly MicrophoneLevelOptions options;
    private readonly RoomFloor? floor;
    private readonly int sampleRate;
    private readonly int frameSamples;
    private readonly double frameSeconds;
    private readonly double levelWeight;
    private readonly float[] pending;
    private float[] output = [];

    private int pendingCount;
    private bool hasLevel;
    private double levelPower;
    private double hangoverLeft;
    private double sustainedSeconds;
    private double gapSeconds;
    private double musicSeconds;

    public MicrophoneLevel(int sampleRate, MicrophoneLevelOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 100);
        this.options = options ?? new MicrophoneLevelOptions();
        this.sampleRate = sampleRate;
        frameSamples = sampleRate / 100;
        frameSeconds = (double)frameSamples / sampleRate;
        levelWeight = 1 - Math.Exp(-frameSeconds / this.options.LevelSeconds);
        pending = new float[frameSamples];
        floor = this.options.RoomFloorEnabled && sampleRate >= RoomFloor.MinimumSampleRate ? new RoomFloor(sampleRate, this.options) : null;
    }

    /// <summary>The gain now, in dB: from 0 to <see cref="MicrophoneLevelOptions.MaxGainDb"/>.</summary>
    public double GainDb { get; private set; }

    /// <summary>Whether the last frame was music: sound, or within the hangover of it.</summary>
    public bool IsMusic => hangoverLeft > 0;

    /// <summary>Whether something stands clearly above the room's own sound now (<see cref="RoomFloor.IsAbove"/>); always true with the room's
    /// floor off. Read from another thread it may be a frame behind.</summary>
    public bool AboveTheRoom => floor?.IsAbove ?? true;

    /// <summary>The share of the band above the room's floor over the last half second, for the diagnostics; 0 with the floor off.</summary>
    public double RoomShare => floor?.MeanShare ?? 0;

    /// <summary>How many samples are held back until the frame they belong to is complete: less than a frame.</summary>
    public int PendingSamples => pendingCount;

    /// <summary>Takes a block of mono samples and returns what to give the buffer: the whole frames the block completed, as they are to be heard
    /// (fewer or more samples than the block had, by up to a frame). Valid until the next call.</summary>
    public ReadOnlySpan<float> Process(ReadOnlySpan<float> samples)
    {
        int frames = (pendingCount + samples.Length) / frameSamples;
        if (output.Length < frames * frameSamples)
        {
            output = new float[frames * frameSamples];
        }

        int written = 0;
        foreach (float sample in samples)
        {
            pending[pendingCount++] = sample;
            if (pendingCount == frameSamples)
            {
                Frame(output.AsSpan(written, frameSamples));
                written += frameSamples;
                pendingCount = 0;
            }
        }

        return output.AsSpan(0, written);
    }

    /// <summary>As <see cref="Process(ReadOnlySpan{float})"/> for a block that was recorded at <paramref name="qpcTicks"/> (its first sample, on the
    /// capture's clock in 100 ns units): <paramref name="firstSampleQpc"/> is when the first sample returned was recorded, which is earlier by what
    /// was held back from the call before. <c>null</c> in, <c>null</c> out.</summary>
    public ReadOnlySpan<float> Process(ReadOnlySpan<float> samples, long? qpcTicks, out long? firstSampleQpc)
    {
        int held = pendingCount;
        firstSampleQpc = qpcTicks - (held * TimeSpan.TicksPerSecond / sampleRate);
        return Process(samples);
    }

    /// <summary>Decides one frame, held in <c>pending</c>, and writes what it becomes.</summary>
    private void Frame(Span<float> heard)
    {
        double power = 0;
        foreach (float sample in pending)
        {
            power += (double)sample * sample;
        }

        power /= frameSamples;
        floor?.Add(pending);
        // A frame of infinities (a driver glitch) is not sound: it would make the level infinite, and then not a number, for the session.
        bool above = power > 0 && double.IsFinite(power) && 10 * Math.Log10(power) >= options.GateDb && AboveTheRoom;
        bool wasMusic = IsMusic;
        if (above)
        {
            sustainedSeconds += frameSeconds;
            gapSeconds = 0;
        }
        else
        {
            gapSeconds += frameSeconds;
            if (gapSeconds > options.SustainGapSeconds)
            {
                sustainedSeconds = 0;
            }
        }

        bool active = above && (wasMusic || sustainedSeconds >= options.SustainSeconds);

        if (active)
        {
            hangoverLeft = options.HangoverSeconds;
            levelPower = hasLevel ? levelPower + (levelWeight * (power - levelPower)) : power;
            hasLevel = true;
        }
        else if (hangoverLeft > 0)
        {
            hangoverLeft = Math.Max(0, hangoverLeft - frameSeconds);
        }

        if (!IsMusic)
        {
            musicSeconds = 0;
            heard.Clear();
            return;
        }

        if (!wasMusic)
        {
            musicSeconds = 0;
        }

        double wanted = Math.Clamp(options.TargetDb - (10 * Math.Log10(levelPower)), 0, options.MaxGainDb);
        double reach = (musicSeconds < options.FastSeconds ? options.FastSlewDbPerSecond : options.SlewDbPerSecond) * frameSeconds;
        GainDb += Math.Clamp(wanted - GainDb, -reach, reach);
        musicSeconds += frameSeconds;

        // A sample that is not a number (a driver glitch) is silence here, as it is for the room's floor: inside the hangover the frame is passed
        // on, and a NaN in the buffer would be in every key and tempo window that holds it.
        float gain = (float)Math.Pow(10, GainDb / 20);
        for (int i = 0; i < frameSamples; i++)
        {
            float sample = pending[i];
            heard[i] = float.IsFinite(sample) ? sample * gain : 0f;
        }
    }
}

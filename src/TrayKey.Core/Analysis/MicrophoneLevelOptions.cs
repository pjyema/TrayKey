// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>The constants of <see cref="MicrophoneLevel"/>, each with where its value came from. The CLI can override the gate and the target (to
/// measure them); the app uses these.</summary>
public sealed record MicrophoneLevelOptions
{
    /// <summary>The RMS, in dBFS, from which a 10 ms frame counts as sound. Until it is measured in a quiet room (the rule is that room's 90th
    /// percentile plus 6 dB, rounded to 1 dB and held to -80 to -60), -72: 12 dB under the buffer's own silence rule, which would take a far
    /// speaker for silence, and above a raw laptop microphone's noise in a quiet room (about -80).</summary>
    public double GateDb { get; init; } = -72;

    /// <summary>The level, in dBFS, sound is brought to: the one the key models read best, chosen from -24, -18 and -12 by the best pooled score
    /// on the speaker, quiet and far proxy sets of GTZAN (mean MIREX 0.633, 0.626 and 0.622 at -24, 0.648, 0.627 and 0.622 at -18, 0.634, 0.636
    /// and 0.622 at -12): -18.</summary>
    public double TargetDb { get; init; } = -18;

    /// <summary>Whether a frame must also stand above the room's own sound (<see cref="RoomFloor"/>) to count as sound. A fixed gate alone takes a
    /// fan or the hiss of a room for music as soon as the room is louder than the gate, which a real room is; the room's floor does not. Off only
    /// to measure what it does.</summary>
    public bool RoomFloorEnabled { get; init; } = true;

    /// <summary>How far above its own floor, in dB, a frequency must stand to count as the room's floor being exceeded: 10, which steady room sound
    /// never does (every steady noise of the proxy sets stayed at 0 % of the band for as long as it lasted) and music heard 5 dB above its room
    /// does at several per cent of the band.</summary>
    public double AboveFloorDb { get; init; } = 10;

    /// <summary>How long, in seconds, a frequency's floor remembers its least power: 5, long enough to span the pauses of any music and short enough
    /// to follow a room whose sound changes (a fan going on).</summary>
    public double FloorSeconds { get; init; } = 5;

    /// <summary>The share of the band, averaged over half a second, that must stand above the floor for there to be sound: 5 %. On the speaker,
    /// quiet and far proxy sets of GTZAN (mean MIREX 0.622, 0.626 and 0.632 at 0.5 % to 2 %) 5 % scores 0.624, 0.633 and 0.625, and 10 % costs the
    /// speaker set 0.02 more; every steady noise is keyless at any of them. What a share alone does not do is silence a real room: with it at 1 %
    /// 51 of 60 cuts of DEMAND's rooms (kitchen, living room, washing room, hallway, office) settle a key, at 5 % 39, because a room's own sound
    /// stands above its floor for a few per cent of the band most of the time and its events for far more (see <see cref="RoomFloor"/> and
    /// <see cref="SustainSeconds"/>).</summary>
    public double MusicShare { get; init; } = 0.05;

    /// <summary>How long, in seconds, something must keep standing above the room, with gaps of no more than <see cref="SustainGapSeconds"/>,
    /// before it counts as music; 0 for no wait: 2. Once it does, a rest within the hangover needs no new wait. A voice, a door or a dish is over
    /// before it is music, so with the share at 5 % 14 of those 60 real-room cuts settle a key where 51 did; the cost is that the first
    /// seconds of every piece are not heard (the first key is about 2 s later; mean MIREX 0.626, 0.625 and 0.613 on the speaker, quiet and far
    /// sets, and 0.540 and 0.590 for music 5 and 10 dB over an office, from 0.648 and 0.658). 3 s scores 0.629, 0.621 and 0.590 and 10 % with
    /// 3 s settles no key in any room but costs 0.05 to 0.10; a 14 dB margin instead of 10 with a 2 s wait scores 0.605, 0.615 and 0.600.</summary>
    public double SustainSeconds { get; init; } = 2;

    /// <summary>The longest gap, in seconds, that does not end a sustained episode: 0.5, longer than the shortest rest between two beats of a
    /// quiet passage and shorter than the pause between a room's events.</summary>
    public double SustainGapSeconds { get; init; } = 0.5;

    /// <summary>The most the stage amplifies, in dB: 40, which brings a far speaker at -58 to -18 and no more. It is the room's floor, not the
    /// gain, that keeps a room out: the gate's -72 lifted by 40 dB is -32 dBFS, far above the buffer's own silence rule.</summary>
    public double MaxGainDb { get; init; } = 40;

    /// <summary>How long after the last frame of sound it still counts as music, in seconds: 2, longer than the rests inside a track and shorter
    /// than the pause between two, so a rest keeps its gain and a silent room is gated.</summary>
    public double HangoverSeconds { get; init; } = 2;

    /// <summary>The time constant, in seconds, of the average level of the frames of sound: 3, so a quiet passage does not move the gain but a
    /// louder song does within a few bars.</summary>
    public double LevelSeconds { get; init; } = 3;

    /// <summary>The fastest the gain moves, in dB a second: 3, slow enough that the level of the music is not heard breathing.</summary>
    public double SlewDbPerSecond { get; init; } = 3;

    /// <summary>The fastest the gain moves in the first <see cref="FastSeconds"/> of music after a quiet room, in dB a second: 30, so the first
    /// key is not late for a song that starts far below the target.</summary>
    public double FastSlewDbPerSecond { get; init; } = 30;

    /// <summary>How long the fast slew lasts after music starts, in seconds: 1.</summary>
    public double FastSeconds { get; init; } = 1;
}

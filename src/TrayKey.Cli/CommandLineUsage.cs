// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli;

/// <summary>What <c>--help</c> prints, and what a command line it cannot use is answered with.</summary>
internal static class CommandLineUsage
{
    public static void Print()
    {
        Console.WriteLine("""
            traykey - live musical key detection from system audio

            Usage:
              traykey                       Listen to system audio (WASAPI loopback)
              traykey --mic                 Listen to the default microphone instead
              traykey --file <audio>        Replay a file through the same pipeline, faster than real time
              traykey --eval <folder>       Score every track whose name contains its key
              traykey --analyse <audio>     Analyse a song whole: key, BPM, key changes, beats and chords (experimental)

            Options:
              -f, --file <path>        WAV, MP3, M4A/AAC, FLAC or WMA file to analyse
              -e, --eval <path>        Folder of labelled tracks, or a manifest file (see below)
              -w, --window <seconds>   Audio per analysis (default 15)
              -i, --interval <seconds> Seconds between analyses once settled (default 5)
              -d, --duration <seconds> Stop after this long (live mode; default: until Ctrl+C)
                  --memory <seconds>   Key smoothing time constant (default 15)
                  --settle <seconds>   Evidence needed before a key is called settled (default 8)
                  --tempo-preferred <bpm>, --tempo-width <octaves>, --tempo-onset <x>, --tempo-clarity <x>,
                  --tempo-compression <x>
                                       Override the tempo detector's settings (defaults 120, 1.0, 0.25,
                                        0.15, 10), for tuning with --eval
              -v, --verbose            With --eval, also print every reading
                  --out <path>         With --eval, write a machine-readable result (JSON)
                  --compare <path>     With --eval, diff against a baseline written by --out: the change in mean
                                        MIREX over the tracks both scored, with its 95 % bootstrap interval, and
                                        the tracks moved a whole error class each way (with a sign test)
                  --threshold <mirex>  With --compare, fail if mean MIREX drops more than
                                        this (default 0.02);
                                        it also fails when the whole interval lies below -0.005
                  --analyse <path>     Analyse one song whole with the engine of the analysis window: the key and
                                        BPM the live path settles on (replayed as a media session playing the
                                        track, as --file --session), where the key changes, the beats, the chords
                                        (experimental; when the chord model is here) and the time taken. The same detectors the
                                        tray uses
                  --lab <file>         With --analyse, write the song's chords as a .lab file (start, end and label
                                        on each line, labels such as A:min and N)
                  --chords             With --eval <folder or manifest of "audio | chords.lab" lines>, score the
                                        chords the whole-song analysis finds, as mir_eval does: the major-minor
                                        and root scores, both segmentation scores, and where the wrong time went
                                        (parallel, relative, fifth, semitone, missed, false). With no reference,
                                        or a folder, report how steady the chords are instead. --jobs, --out and
                                        --compare work as for keys
                  --chord-model traykey|madmom
                                       With --analyse or --eval --chords, the network the chords are read with:
                                        TrayKey's own (the default, as the app) or madmom's, to compare them.
                                        madmom's hears no key: with --sections-eval the readings answer alone
                  --chord-shift <seconds>
                                       With --analyse or --eval --chords, move every chord boundary by this many
                                        seconds (default -0.05, half a frame)
                  --chord-shortest <seconds>
                                       With --analyse or --eval --chords, the shortest chord kept; a shorter one
                                        is given to its longer neighbour (default 0.3)
                  --chord-fold <seconds>
                                       With --analyse or --eval --chords, the longest stretch of a rare chord taken
                                        back into the chord beside it when it is that chord's relative or parallel
                                        (an E-flat after a C minor); 0, the default, turns it
                                        and --chord-pairs off (1.5 suits madmom's network)
                  --chord-fold-share <share>
                                       With --chord-fold, how small a part of the song that chord must be next to its
                                        neighbour's (default 0.35)
                  --chord-fold-length <share>
                                       With --chord-fold, how long that chord may be next to its neighbour's
                                        stretch, as a share of it (default 0.4)
                  --chord-pairs <times>
                                       With --chord-fold, a chord split into two modes of one root (an A major of a
                                        second beside an A minor) joins into the mode the song has at least this many
                                        times more of; 0 turns it off (default 2)
                  --chord-beats none|snap
                                       With --analyse or --eval --chords, whether the beats the analysis found
                                        decide where a chord changes: snap (the default) moves each change to the
                                        nearest beat or half beat within 0.12 s, none leaves the decoded path as it is
                  --chord-gain-db <dB>
                                       With --eval --chords, play every file this much louder (negative: quieter)
                                        before it is analysed: how much the chord score depends on level
                  --chord-detune-cents <cents>
                                       With --eval --chords, play every file this many cents higher (negative:
                                        lower), decoded at another rate and its reference's times scaled to match:
                                        how much the chord score depends on tuning
                  --json               With --analyse, write the report as JSON (without the waveform and notes)
                  --sections-eval <manifest>
                                       Research: replay each labelled track of a manifest as a session plays it
                                        and count the changes of key the whole-song analysis finds in it (a clip of
                                        one key should have none); --jobs and --cache work as for --eval
                  --splices <n>        With --sections-eval, also join n pairs of tracks in unrelated keys with a
                                        hard cut and report how many cuts the analysis finds within 30 s
                  --pool <run>=<baseline>
                                       Compare finished runs with their baselines, several at once (repeat
                                        --pool): each corpus, then one interval pooled over all of them, every
                                        corpus weighing the same. Reads JSON only
                  --jobs <n>           With --eval or --one-shot, analyse n tracks at once (default 1). The
                                        report is the same for any n; the detector times include the contention
                  --export-features <file.jsonl>
                                       With --eval, write one JSON line per key analysis: the window's scores
                                        from every model, its chroma, bass chroma and tuning, and the truth.
                                        What tools/research/ fits on
                  --labels tags|names  With --eval on a folder, read each file's key from its "initial key"
                                        tag (what Mixed In Key writes) instead of its name (the default)
                  --with <models>      With --export-features, also run skey or madmom (comma-separated) on
                                        every window analysed and record their scores: what a fusion is fitted on
                  --dump <dir>         With --file or --eval, dump every DSP stage per reading
                  --local-keys <dir>   With --eval, a folder of "<track name>.csv" files ("start;end;key" in
                                        seconds, e.g. 12.5;40.1;F:maj): also score the key shown against the
                                        key of each moment, for music that modulates
                  --cache <dir>        With --file or --eval, keep the key model's answer for every window of audio in
                                        this directory and reuse it, so a sweep over --memory or --settle
                                        pays for the model once. Analyses fall on a 2.5 s grid but a run
                                        visits only some of it, so fill the grid first with one run at
                                        --interval 2.5; a different --window cuts different windows. One
                                        run per directory; use a fresh one when the detector's code changes
                  --key-only           With --eval, skip tempo and the chroma comparison, for sweeps of key
                                        smoothing. Its --out is not a baseline: it has no tempo results
                  --one-shot           With --eval, give the key model each whole track in one call and score the
                                        answer: no windows, no smoothing, as in S-KEY's paper. What the
                                        model does with all the audio at once. Its --out is not a baseline
                  --score <file>       With --eval, score another tool's key predictions (tab-separated
                                        name and key, e.g. a Mixed In Key export) against the same labels,
                                        instead of running a detector
                  --beats              The beat light's pulse. Without --eval: the beats
                                        the light is told of, live from the system audio or from --file, each with
                                        its time, the tempo and how sure the pulse is. With --eval <manifest of
                                        "audio | beats" lines>, replay the pulse over each track, on the tempo the
                                        panel shows, and score the beats it told of as mir_eval does, after its trim
                                        of the first 5 s: F-measure, CMLc, CMLt, AMLc and AMLt, the median signed
                                        error and the most beats in any second, and the same for the beats it
                                        expected a period ahead; how often a beat is right by how sure the pulse
                                        was (what the fade is read from); --jobs, --out and --compare work as for
                                        keys. With --score <folder>, score another tool's beat files (one .beats
                                        or .txt per track, the time first on each line) instead
                  --beats-out <file>   With --beats --file, write the beats the light was told of as a .beats file.
                                        With --eval, a folder: told/ and expected/, one file for each track
                  --pulse-dump <file>  With --beats --file, write the pulse's state at each frame of the panel as CSV
                  --transitions       With --eval, also splice pairs of tracks back to back (a hard cut and
                                        a 6 s crossfade) and measure how the display copes
                  --pairs <n>          With --transitions, how many pairs (default 24)
                  --gap <seconds>      With --transitions, put this much digital silence between the two
                                        tracks, as a player that pauses between songs does. The crossfade
                                        is skipped: a gap and a fade do not go together
                  --session            With --eval or --file, replay as if a media session were playing each track from
                                        its first sample (the tray's usual case): a silence is a rest in the
                                        track, not the end of it. With --transitions, the replays where the new
                                        track is announced get it too
                  --gaps <sound>:<silence>
                                       With --eval, play every track with silence inserted into it: after
                                        every <sound> seconds, <silence> seconds of nothing (3:6 is the slow
                                        piece with long rests). Nothing is removed, so the score's distance
                                        from the same run without --gaps is what silence costs
                  --key-detector <d>   Force skey (errors if the model is missing), madmom (madmom's key
                                        network alone), fused (both, their log-probabilities
                                        summed) or chroma (the model-less fallback, used even if the
                                        model is present).
                  --fusion-weights <s,m[,minor]>
                                       With --key-detector fused, S-KEY's and madmom's weights, and a bias on
                                        the minor keys (default: fitted, 0.387,0.445,0.202; 1,1,0 is the
                                        plain product)
                                        Default: what the tray runs, TrayKey's own networks; without their
                                        file madmom's network, else none.
                  --no-media-sessions  Live mode: ignore Windows' media sessions. By default a new track
                                        (title or artist changing in the player) starts a new analysis, and
                                        the track is printed; this shows what the audio alone does.
                  --mic                Live mode: listen to Windows' default microphone (the sound in the room)
                                        instead of the PC's sound. Media sessions are off: they say nothing of
                                        the room. Not with --file, --eval or --beats
                  --mic-processing <raw|windows>
                                       With --mic: raw, the device's own signal (the default, when it offers it
                                        and else Windows' own), or windows, with Windows' noise suppression,
                                        echo cancellation and automatic gain, to compare
                  --levels             With --mic: print the microphone's level once a second, in dBFS: the
                                        whole second's RMS, the 10th and 90th percentile of its 10 ms blocks,
                                        and the loudest sample, then the share of the band above the room's own
                                        sound, the stage's gain and whether it hears music
                  --as-microphone      With --file or --eval: play every track through the stage a microphone's
                                        audio goes through (gated, and brought to a music level) before it is
                                        analysed, to measure what that stage costs and gains
                  --mic-gate <dBFS>, --mic-target <dBFS>
                                       With --mic or --as-microphone: this run's gate (below it a 10 ms frame
                                        is not sound; default -72) and the level sound is brought to (default
                                        -18)
                  --mic-floor <dB|off>, --mic-share <share>
                                       With --mic or --as-microphone: how far, in dB, a frequency must stand above
                                        the room's own sound (default 10) or off for the gate alone, and the share
                                        of the band that makes sound (default 0.05)
                  --mic-sustain <s>    With --mic or --as-microphone: how long, in seconds, sound must last before
                                        it is music, 0 for no wait (default 2)
              -h, --help               Show this help

            Labelling tracks for --eval, any of:
              "Artist - Title [G# major].mp3"   key in brackets or parentheses
              "8A - Artist - Title.mp3"         Camelot prefix, as Mixed In Key writes it
              "Artist - Title - Abm.mp3"        key as the last " - " part
              or a manifest text file with one "<path> | <key>" per line.
            Add the tempo to score BPM too: "8A - 128 - Title.mp3" (Mixed In Key style),
            "Title [Am] (128 BPM).mp3", or "<path> | <key> | <bpm>" in a manifest.| <key>" per line.

            The model must be fetched first:  pwsh models/fetch-models.ps1
            """);
    }
}

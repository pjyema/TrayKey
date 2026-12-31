# ACCURACY.md - how often it is right, and how that was measured

The [README](../README.md) gives the headline numbers; this is every measurement it quotes, with its caveats. How the microphone does is in
[USAGE.md](USAGE.md#listening-through-the-microphone).

Measured by replaying labelled music through the live path, so each number is what the tray would have
shown. The method and what each default rests on are in [`docs/research/`](research/README.md).

**Key**, mean MIREX score (1 for the right key, partial credit for a fifth, the relative or the
parallel key), with the share exactly right:

| | GiantSteps+ (544 EDM tracks, expert labels) | GTZAN (837 clips, 9 genres) | FMAKv2 (640 full songs, 17 genres) |
|---|---|---|---|
| **TrayKey, live** (its own networks) | **0.85** (81 %) | **0.77** (72 %) | **0.80** (75 %) |
| TrayKey, live (madmom alone, when its own networks are missing) | 0.80 (76 %) | 0.67 (61 %) | 0.73 (67 %) |
| TrayKey 1.1, live (S-KEY and madmom) | 0.81 (77 %) | 0.72 (66 %) | 0.76 (71 %) |
| TrayKey, live (S-KEY alone) | 0.78 (73 %) | 0.65 (59 %) | 0.73 (69 %) |
| Mixed In Key 10.3 (whole files) | 0.83 (79 %) | - | - |
| rekordbox 7.12 (whole files) | 0.72 (65 %) | - | - |

Mixed In Key reads each whole file, and on electronic music cannot be told apart from TrayKey live (0.833 against 0.845). On GiantSteps
Key's original labels (604 tracks), TrayKey scores 0.75 (71 %), Mixed In Key 0.74 (69 %) and rekordbox 0.64 (57 %), and again the first
two cannot be told apart. Those labels are older, and experts re-annotating the
set disagreed with 18 % of them.

The rows for madmom and S-KEY were measured before a settled key gave way sooner to a new song, which moved TrayKey's own row by 0.006 at most.

The networks learned from some of FMAKv2's other songs, by other artists, so its column flatters them a little. None of the
songs in the table was learned from.

When it is wrong it is usually musically close: the relative major or minor, or a neighbour on the Camelot wheel,
which still mixes. No key detector is right every time.

**Tempo**, share of tracks within 4 % of the true BPM, and allowing the octave error (87 against 174)
that a BPM range can fold away:

| GiantSteps Tempo (EDM) | Ballroom | GTZAN |
|---|---|---|
| 73 % / 86 % | 69 % / 92 % | 70 % / 91 % |

It is weakest on waltzes and on jazz and classical without a steady beat.

**Track changes:** with a player that uses Windows' media controls (Spotify, browsers, most players),
the old key disappears as soon as the next track starts, and the new one shows after about 3 to 4 seconds (5 to 10
through a slow crossfade) and settles after about 18. With
no media controls, a gapless change usually takes about 20 seconds to show, as the readings stop resembling the old song's; about
one change in 60 never shows within 75 s, mostly to a song whose key is hard to hear. The recent tracks list keeps for each song the key it was in longest and its typical tempo, so a
song with an outro in another key keeps its own key.

**The beat** (the key tile's light), replayed through the live pulse, on the app's own tempo, over GTZAN's 998 clips and Ballroom's 685, scored as the beat-tracking field does (a beat is right within 70 ms; *continuity* asks for a
run of right beats at the right tempo, after the first 5 s):

| | GTZAN | Ballroom |
|---|---|---|
| beats within 70 ms of an annotated one (F-measure) | **82 %** | 92 % |
| right at the annotated tempo throughout (CMLt) | **67 %** | 84 % |
| right at any of the usual levels: double, half, off-beat (AMLt) | 84 % | 91 % |

The light is told of a beat about 8 ms after it falls, and a loopback packet is stamped with the time it will play, so on wired speakers the light is drawn 6-39 ms before the sound (measured live). Ballroom is very probably in the beat
model's training data, so GTZAN's column is the one to read. **No corpus we could test holds electronic dance music**, which the first songs most people play will be; the light is the part of the app tested least on it.

# Choices made on purpose

Some of TrayKey's behaviour looks like a bug until you know what it trades. Each item below was measured, and changing it means
measuring again.

## Silence inside a song

**With a media session playing, a rest is not a new song.** Slow music with long rests (a chord, six seconds of nothing, a chord) once made
the key follow each chord. Any silence of a second or more reset the smoothing, so with silence inserted into every track nothing ever
settled (mean MIREX 0.000).

Three parts fixed it, and each was needed:

1. A playing session bridges the silence.
2. The trackers run on the clock of music heard, so a rest neither ages the evidence nor counts as new audio.
3. The key model is given a window of music only, with the audible blocks joined.

The first two alone stopped the flapping, but the display then settled steadily on the wrong key: the model was reading windows that were
mostly zeros. With all three, every corpus came back to its ungapped score with silence inserted (GiantSteps Key 0.690 against 0.692, GTZAN
0.646-0.659 against 0.650).

**With no session, a silence of a second or more still starts a new analysis.** Without the player's word, no threshold can tell a rest
inside a slow piece from the end of a song. A pause between songs should start over: it settles the new song at a median 18 s.

## The first key at 3 s, drawn faded

While buffering, the next analysis is due as soon as the audio the detector needs has arrived (3 s for the key, 6 s for the tempo), not at
the next 2.5 s tick. After an announced track change, the first key now shows at 3 s instead of 5 s, with no loss of accuracy beyond the
noise of the comparison (±0.01).

The cost is a busier provisional display: key changes per minute of display time rose by 15-35 %, because the first guess comes from 3 s of
audio. So the provisional key is drawn faded, with a question mark, until it settles at about 18 s. An extra warm-up reading at 1.5 s added
only more provisional changes and was not kept.

## One steady key, not the key of each moment

The display is smoothed to stay put: about 18 s to settle, and well under one key change a minute on most music. It settles on a key the
music really visits and mostly holds it. It does not chase a modulation, and on classical music and modulating pop it spends less time on
the key of the moment than on the main key ([Key](key.md#key-sections-in-the-song-window)). The song window's key sections show where a
song changes key.

## The microphone's room check

Through the microphone, a quiet but real room once still showed a key. The microphone path learns the room's own sound
(`RoomFloor`, minimum statistics over 5 s). A sound only counts as music when it stands well above that floor on enough of the band, for
long enough (`MicrophoneLevelOptions`):

- **5 % of the band at least 10 dB above the floor.** Steady room noise never reaches it.
- **Held for 2 s, with gaps of at most 0.5 s.** A voice, a door or a dish is over before it counts as music.

Measured on recordings of real rooms (kitchen, living room, washing room, hallway, office: the DEMAND corpus), as the number of 60 cuts
that settled a key:

| Setting | Real-room cuts that settled a key | Music processed to sound like a speaker in a room |
|---|---|---|
| 1 % of the band, no wait | 51 of 60 | about 0.62-0.63 |
| 5 %, no wait | 39 of 60 | 0.62-0.63 |
| **5 %, 2 s wait (ships)** | **14 of 60** | 0.613-0.626; the first key about 2 s later |
| 10 %, 3 s wait | 0 | 0.05-0.10 lower |

The shipped setting is the knee of that trade-off.

What it costs: music only 5-10 dB louder than a lively office loses 0.07-0.11 MIREX. What it does not do: talk that goes on, or a room with
a tonal hum, can still show a key, because level alone cannot separate them from music.

## The light's delay

A wired or built-in output plays sound at the time the loopback stamp says, so the light needs no delay. A Bluetooth output plays it a
tenth to a quarter of a second later, and no Windows call says how much. *Automatic*, the default, waits 200 ms on Bluetooth and nothing on
wired output (`LightDelays`). The 200 ms is the middle of the 100-250 ms that the codecs Windows uses (SBC, AAC) add. It is set by eye, as
no measurement of a PC to headphones exists. On the microphone the light never waits: what it hears is already late.

## The notes view moves slowly on purpose

The twelve note bars read the last 3 s of audio and ease towards each new reading on a critically damped spring with a half-life of 0.12 s.

| On 28 songs | Reversals a minute per bar | Big jumps a minute |
|---|---|---|
| The first version (2 s window, fast ease) | 31.8 | 3.0 |
| **3 s window, spring of 0.12 s (ships)** | **24.4** | **0.1** |

The cost is a chord change taking 1.6 s instead of 1.1 s to reach 63 %, and about 0.75 % of one core while the panel is open.

## Idle means idle

The panel and every animation run on a frame clock that only ticks while something on screen is moving. While the panel is hidden, no
timer runs. WASAPI loopback delivers no buffers at all while the output plays silence, so a silent PC costs nothing. The flip side is that
silence looks the same whatever its cause. A player that says it is playing while no sound arrives (sound sent to another output,
exclusive mode, protected audio) is noticed by `InaudiblePlaybackWatch`. Its one timer runs only between a player starting and its first
sound.

**The budget** (`tools/measure-idle.ps1`):

- Under 0.5 % of one core while idle.
- No timer wake-ups of the app's own.
- Handles, GDI objects and private bytes flat over a long run.
- The working set is recorded but has no limit.

Measure on a quiet machine: the script refuses to start next to any process above 1 % of a core.

**Levers, if a figure is ever over budget**, each to be measured before and after:

- a fast path for packets WASAPI flags as silent (skip the resampler, just advance the clock);
- EcoQoS for the analysis thread only, never the capture thread;
- GC settings.

The model input already goes through one reused buffer (see [Audits](audits.md) and [Components](components.md)).

## The default hotkey: Win+Shift+K

The panel opens from any app with Win+Shift+K.

| Candidate | Why not |
|---|---|
| Ctrl+Alt+K | Windows reports AltGr as Ctrl+Alt, and AltGr+K types a letter on 44 of the 203 keyboard layouts Windows ships (ł, ķ and others). The hotkey would take that letter away in every app |
| Ctrl+Alt+Shift+K | still types on 23 layouts, and three modifiers are uncomfortable |
| Ctrl+Shift+K, Alt+Shift+K | taken inside common apps (Word, Outlook, VS Code, Firefox) |
| Win+K, Win+Alt+K | Windows' own |
| Win+Ctrl+K | free, but Win+Ctrl is the family Windows keeps for itself |

Win+Shift+K is free, is not in Microsoft's or PowerToys' lists, cannot be typed on an AltGr layout, and has the hand shape of Win+Shift+S.
If Windows or another app claims it one day, the setting says so instead of failing.

## No translucent backdrop

Acrylic and Mica were tried on the panel and removed. They need the client area painted black under an extended frame, and then WinForms'
GDI text loses its alpha: dark text disappears on the light theme. They also fall back to solid when transparency is off. The solid
palette reads the same at a glance. Rounded corners, the hairline border and the system shadow come from three DWM calls.

## The tempo's clarity gate, the chords' snap, the certainty words

These have their own pages: the gate at 0.05 in [Tempo and beat](tempo-and-beat.md#the-clarity-gate-005), the snap to the nearest beat in
[Chords](chords.md#where-a-change-is-drawn-and-the-shortest-chord), and the words as measured hit rates in [Key](key.md#the-certainty-words).

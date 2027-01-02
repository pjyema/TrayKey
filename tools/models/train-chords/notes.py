# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Turns the score beside a set's sound into piano rolls, which teach the bass and the pitch classes: notes.py <set> [...]

A roll is [frames, 96 semitones from A0], frame k centred on k * 0.1 s. Bit 0: the note sounds in the frame; bit 1: it starts there; bit 2: it is the
lowest one sounding. Drums are left out, and a note outside the range is moved by octaves. A piece with no score holds 128 throughout. The score also
tells how far from it a recording is tuned, which goes in the set's table: training centres on it (train.py, augment).
"""
import csv
import io
import json
import sys
import zipfile
from concurrent.futures import ThreadPoolExecutor

import numpy as np
import yaml

from corpora import DATASETS, FEATURES, NOTES
from features import semicolons
from frontend import BINS

AAM = DATASETS / "aam/0001-1000-annotations-v1.1.0.zip"


def roll(notes, frames):
    """notes: (start, end, midi number), in seconds"""
    a = np.zeros((frames, NOTES), np.uint8)
    for start, end, midi in notes:
        r = int(midi) - 21
        r = r % 12 if r < 0 else r if r < NOTES else NOTES - 12 + r % 12
        i = min(max(int(np.floor(start * 10 + .5)), 0), frames - 1)
        a[i:min(max(int(np.ceil(end * 10 - .5)), i + 1), frames), r] |= 1
        a[i, r] |= 2
    sounding = np.flatnonzero((a & 1).any(1))
    a[sounding, (a & 1).argmax(1)[sounding]] |= 4
    return a


def composed(name):
    return [(r["start"], r["end"], r["pitch"]) for r in json.loads((DATASETS / f"composed/notes/{name}.json").read_text())]


def aam(name):
    """A row lists the notes sounding from its time on, for each instrument, with a "+" before those that start there."""
    with zipfile.ZipFile(AAM) as z:
        text = z.read(f"{name.split('_')[0]}_onsets.arff").decode("utf-8", "replace")
    columns = [line.split("'")[1] for line in text.splitlines() if line.startswith("@ATTRIBUTE")][1:]
    rows = []
    for line in filter(str.strip, text[text.index("@DATA") + 5:].splitlines()):
        time, _, rest = line.partition(",")
        rows.append((float(time), [cell.strip("[]") for cell in rest.strip("'").split("','")]))
    notes = []
    for c, instrument in enumerate(columns):
        on = {}
        for time, cells in rows if "Drum" not in instrument else ():
            listed = [n.strip() for n in cells[c].split(",") if n.strip()] if c < len(cells) else []
            now, fresh = {int(n.lstrip("+")) for n in listed}, {int(n) for n in listed if n[0] == "+"}
            for midi in [m for m in on if m not in now or m in fresh]:
                notes.append((on.pop(midi), time, midi))
            for midi in now:
                on.setdefault(midi, time)
        notes += [(start, rows[-1][0] + .5, midi) for midi, start in on.items()]
    return notes


def musicnet(name):
    rate = 44100
    return [(int(r["start_time"]) / rate, int(r["end_time"]) / rate, int(r["note"])) for r in csv.DictReader(open(DATASETS / f"musicnet/{name}.csv"))]


def slakh(name):
    """The parts that are in the mix and have a pitch."""
    import pretty_midi

    folder = next((DATASETS / "slakh").glob(f"*/{name}"))
    stems = yaml.safe_load((folder / "metadata.yaml").read_text())["stems"].items()
    unpitched = ("sound effects", "percussive")
    out = {k for k, stem in stems if stem["is_drum"] or not stem.get("audio_rendered") or stem["inst_class"].lower() in unpitched}
    parts = [pretty_midi.PrettyMIDI(str(p)) for p in sorted(folder.glob("MIDI-S*.mid")) if p.stem.removeprefix("MIDI-") not in out]
    return [(n.start, n.end, n.pitch) for part in parts for i in part.instruments if not i.is_drum for n in i.notes]


def guitar(name):
    import pretty_midi

    player, what, _ = name.split("-")
    with zipfile.ZipFile(DATASETS / f"guitar-techs/{player}_chords.zip") as z:
        midi = pretty_midi.PrettyMIDI(io.BytesIO(z.read(f"{player}_chords/midi/midi_{what}.mid")))
    return [(n.start, n.end, n.pitch) for i in midi.instruments for n in i.notes]


def rubato(name):
    path = DATASETS / f"rubato/02_Annotations/ann_audio_noteEvents/{name}.csv"
    return [(float(r["start"]), float(r["end"]), int(float(r["pitch"]))) for r in semicolons(path)] if path.exists() else None


def tuning(frames, rolls):
    """How far above its score a recording sounds, in semitones: the shift at which its spectrogram has the most energy on the score's notes."""
    middle, x = np.arange(24, 72), frames[:3000].astype(np.float32)
    x = x - x.mean(1, keepdims=True)
    fit = np.array([(x[:, middle * 3 + 1 + s] * (rolls[:3000, middle] & 1)).sum() for s in range(-4, 5)])      # bins of a third of a semitone
    k = int(np.clip(fit.argmax(), 1, len(fit) - 2))
    below, top, above = fit[k - 1:k + 2]
    curve = below - 2 * top + above
    return round(float(k - 4 + .5 * (below - above) / curve) / 3, 3) if curve < 0 else 0.


def make(kind):
    about = FEATURES / f"{kind}.json"
    whole = json.loads(about.read_text(encoding="utf-8"))
    table, made = whole["tracks"], FEATURES / f"notes-{kind}.npy"
    frames = np.memmap(FEATURES / f"{kind}.u8", np.uint8, "r").reshape(-1, BINS)
    a = np.lib.format.open_memmap(f"{made}.part", "w+", np.uint8, (len(frames), NOTES))

    def one(t):
        notes, part = globals()[kind](t["name"]), slice(t["offset"], t["offset"] + t["frames"])
        if notes is None:
            a[part] = 128
            return False
        a[part] = rolls = roll(notes, t["frames"])
        t["tuning"] = tuning(frames[part], rolls)
        return True

    with ThreadPoolExecutor(4) as pool:
        scored = sum(pool.map(one, table))
    a.flush()
    del a
    made.with_name(f"{made.name}.part").replace(made)
    about.write_text(json.dumps(whole, ensure_ascii=False), encoding="utf-8")
    print(f"{kind}: {scored} of {len(table)} with a score", flush=True)


if __name__ == "__main__":
    for s in sys.argv[1:]:
        make(s)

# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Gives every frame of a set a chord and a key (corpora.py says what the numbers mean):

    labels.py <set> [...]                                   from the set's own labels
    labels.py <set> --notes <run> [--sound <run>]           from its piano rolls and its sound

With --notes the chords come from the set's piano rolls, by a network that learned chords from scores whose chords are known (train.py --notes): for
the sets that have notes and no chords. With --sound a network that listens is asked too. Where they are not sure the frame is left unlabelled.

A chord keeps its triad only. One that is neither major nor minor is X, except that a power chord or a suspended one still teaches its root.

corrections.csv holds what an audit of every label against the notes and the sound found wrong: silence named as a chord, a third that nobody plays in
the whole piece, slips of the pen, tracks whose sound is late, and the tuning of recordings that come without notes.
"""
import argparse
import functools
import json
import re
import zipfile
from pathlib import Path

import numpy as np

import notes
from corpora import DATASETS, FEATURES, MOST_OFF, NONE, ROOT, X, load, trained, viterbi, whole
from features import semicolons
from network import normalise, rolls

LETTER, MAJOR_SCALE = dict(C=3, D=5, E=7, F=8, G=10, A=0, B=2), (0, 2, 4, 5, 7, 9, 11)
FRAME_RATE = 10
GUITAR_KINDS = {"maj": (0, 4, 7), "min": (0, 3, 7), "dim": (0, 3, 6), "aug": (0, 4, 8), "7": (0, 4, 7, 10), "Maj7": (0, 4, 7, 11),
                "m7": (0, 3, 7, 10), "m7b5": (0, 3, 6, 10)}
SURE = .6                                           # the least a label from notes may have, over half a second


def pitch(name):
    """"Eb" -> 6: the pitch class, A being 0"""
    letter, signs = re.fullmatch(r"([A-G])([#b]*)", name).groups()
    return (LETTER[letter] + signs.count("#") - signs.count("b")) % 12


def semitones(degree):
    """"b7" -> 10"""
    signs, number = re.fullmatch(r"([#b]*)(\d+)", degree).groups()
    step = int(number) - 1
    return MAJOR_SCALE[step % 7] + 12 * (step // 7) + signs.count("#") - signs.count("b")


def chord_class(root, intervals):
    """What sounds up to the fifth says the triad: a seventh, a sixth or a ninth on top changes nothing."""
    notes = {i for i in intervals if i < 12}
    thirds, fifths = notes & {3, 4}, notes & {6, 7, 8}
    if len(thirds) == 1:
        return root + 12 * (3 in thirds) if not fifths or 7 in fifths else X
    return ROOT + root if not thirds and 7 in notes else X


def harte(text):
    """A chord with its degrees written out: "C:(b3,5)/G" is C minor."""
    text = text.strip().strip('"')
    if text in ("", "N"):
        return NONE
    root, _, degrees = text.split("/")[0].partition(":")
    return chord_class(pitch(root), [semitones(d) for d in re.split(r"[,\s]+", degrees.strip("()")) if d])


def key_class(text):
    """A key written "D#:maj" or "D# major"."""
    tonic, mode = re.split(r"[:\s]+", text.strip().strip('"'))
    return pitch(tonic[0].upper() + tonic[1:]) + 12 * mode.lower().startswith("min")


@functools.cache
def composed_keys():
    lines = (DATASETS / "composed/_train.jsonl").read_text(encoding="utf-8").splitlines()
    return {more["name"]: more["segments"] for more in (json.loads(line)["more"] for line in lines)}


def composed(t):
    """A .lab file beside the tracks for each one's triads, and the keys the program chose."""
    triads = dict(maj=(0, 4, 7), min=(0, 3, 7), sus2=(0, 2, 7), sus4=(0, 5, 7)) | {"5": (0, 7)}

    def chord(text):
        root, _, kind = text.partition(":")
        return NONE if text == "N" else chord_class(pitch(root), triads[kind]) if kind in triads else X

    rows = (line.split("\t") for line in (DATASETS / f"composed/chords/{t['name']}.lab").read_text(encoding="utf-8").splitlines())
    return [(float(a), float(b), chord(c)) for a, b, c in rows], [(s["start"], s["end"], key_class(s["key"])) for s in composed_keys()[t["name"]]]


def rubato(t):
    """Chords and keys by people, in the recording's own time."""
    base = DATASETS / "rubato/02_Annotations"
    chords, keys = (base / f"ann_audio_{what}/{t['name']}.csv" for what in ("chord", "localkey"))
    return ([(float(r["start"]), float(r["end"]), harte(r["extended"])) for r in (semicolons(chords) if chords.exists() else ())],
            [(float(r["start"]), float(r["end"]), key_class(r["key"])) for r in (semicolons(keys) if keys.exists() else ())])


def aam(t):
    """A chord for each beat and a key for each part, both exact: the pieces are composed by a program."""
    def rows(z, what):
        text = z.read(f"{t['name'].split('_')[0]}_{what}.arff").decode()
        return [line.replace("'", "").split(",") for line in text.splitlines() if line.strip() and line.strip()[0] not in "@%"]

    def chord(text):
        known = re.fullmatch(r"([A-G][#b]*)(maj|min)", text)
        return pitch(known[1]) + 12 * (known[2] == "min") if known else NONE if text in ("N", "NC", "N.C.", "") else X

    with zipfile.ZipFile(DATASETS / "aam/0001-1000-annotations-v1.1.0.zip") as z:
        beats, parts = rows(z, "beatinfo"), rows(z, "segments")
    starts = [float(b[0]) for b in beats] + [t["frames"] / FRAME_RATE]
    return ([(start, end, chord(b[3])) for b, start, end in zip(beats, starts, starts[1:])],
            [(float(p[0]), float(q[0]), key_class(re.sub("(maj|min)", r":\1", p[3]))) for p, q in zip(parts, parts[1:]) if p[3]])


def guitar(t):
    """Single chords: a file's name says their kind, and the notes of each say its root."""
    kind, groups, rows = t["name"].split("-")[1].split("_")[1], [], []
    for note in sorted(notes.guitar(t["name"])):
        if groups and note[0] - groups[-1][0][0] < 1:
            groups[-1].append(note)
        else:
            groups.append([note])
    for group in groups:
        long = np.median([end - start for start, end, _ in group])
        group = [n for n in group if n[1] - n[0] > .3 * long]                      # the blip of another string is no note of the chord
        sounding, shape = {(midi - 69) % 12 for _, _, midi in group}, GUITAR_KINDS[kind]
        roots = [r for r in range(12) if sounding <= {(r + i) % 12 for i in shape}]
        if len(roots) == 1 and len(sounding) >= 3:
            rows.append((group[0][0], float(np.median([end for _, end, _ in group])), chord_class(roots[0], shape)))
    return rows, []


def one_key(t):
    return [], [(0, t["frames"] / FRAME_RATE, key_class(t["label"]))]


fmaktrain = beatport = one_key


def spread(rows, frames):
    """(start, end, class) -> a class for each frame, which stands for the moment k / FRAME_RATE"""
    out = np.full(frames, X, np.uint8)
    for start, end, value in rows:
        first, last = (max(0, int(np.ceil(s * FRAME_RATE - 1e-6))) for s in (start, end))
        out[first:last] = value
    return out


def from_notes(s, run, listeners):
    """By the notes, and for a piece that teaches by its sound as well: two answers that err apart. A piece held out is labelled by its notes alone,
    or its labels would favour the networks that listen."""
    net, _ = trained(run)
    net.cuda()
    heard = [trained(listener)[0].cuda() for listener in listeners]
    chord = np.full(len(s["frames"]), X, np.uint8)
    for t in s["table"]:
        part = slice(t["offset"], t["offset"] + t["frames"])
        score = np.asarray(s["rolls"][part])
        if score[0, 0] & 128:                       # there is none
            continue
        logp = whole(net, score, rolls)["chord"]
        if heard and t["taught"] and abs(t["tuning"]) <= MOST_OFF:                 # further off, the sound names the next semitone's chords
            logp = (logp + sum(whole(n, np.asarray(s["frames"][part]), normalise)["chord"] for n in heard) / len(heard)) / 2
        path, p = viterbi(logp, 2), np.exp(logp)
        p /= p.sum(1, keepdims=True)
        smooth = np.stack([np.convolve(p[:, c], np.ones(5) / 5, "same") for c in range(p.shape[1])], 1)
        chord[part] = np.where(smooth[np.arange(len(path)), path] >= SURE, path, X)
    return chord, np.full(len(chord), X, np.uint8)


@functools.cache
def corrections():
    """(set, piece) -> its rows: start, end and chord, or "late" or "tuning" with a number"""
    found = {}
    for line in Path(__file__).with_name("corrections.csv").read_text(encoding="utf-8").splitlines()[1:]:
        kind, piece, start, end, chord = line.split(",")
        found.setdefault((kind, piece), []).append((start, end, chord))
    return found


def correct(kind, piece, chord, rows=None):
    """Writes a piece's corrections over its labels, in place; rows are its chords as written, for a piece whose sound is late."""
    fixes = corrections().get((kind, piece["name"]), [])
    late = next((float(x) for start, _, x in fixes if start == "late"), 0)
    if late and rows:
        chord[:] = spread([(a + late, b + late, c) for a, b, c in rows], len(chord))
        chord[0] = chord[1]
    for start, end, text in fixes:
        if start == "tuning":
            piece["tuning"] = float(text)
        elif start != "late":
            root, _, triad = text.partition(":")
            value = dict(N=NONE, X=X)[text] if text in ("N", "X") else pitch(root) + {"maj": 0, "min": 12, "5": ROOT}[triad]
            first, last = (max(0, int(np.ceil((float(t) + late) * FRAME_RATE - 1e-6))) for t in (start, end))
            chord[first:last] = value


def main():
    p = argparse.ArgumentParser()
    p.add_argument("sets", nargs="+")
    p.add_argument("--notes", metavar="RUN")
    p.add_argument("--sound", metavar="RUN[+RUN...]", default="")
    a = p.parse_args()
    for kind in a.sets:
        if a.notes:
            s = load(kind)
            chord, key = from_notes(s, a.notes, a.sound.split("+") if a.sound else [])
            for t in s["table"]:
                correct(kind, t, chord[t["offset"]:t["offset"] + t["frames"]])
        else:
            about = json.loads((FEATURES / f"{kind}.json").read_text(encoding="utf-8"))
            chord, key = (np.full(sum(t["frames"] for t in about["tracks"]), X, np.uint8) for _ in range(2))
            for t in about["tracks"]:
                part = slice(t["offset"], t["offset"] + t["frames"])
                chords, keys = globals()[kind](t)
                chord[part], key[part] = spread(chords, t["frames"]), spread(keys, t["frames"])
                correct(kind, t, chord[part], chords)
            (FEATURES / f"{kind}.json").write_text(json.dumps(about, ensure_ascii=False), encoding="utf-8")
        np.savez(FEATURES / f"labels-{kind}.npz", chord=chord, key=key)
        known = chord[chord <= NONE]
        print(f"{kind}: chords on {len(known) / len(chord):.3f} of the time ({(known < 12).mean():.2f} major, {(known == NONE).mean():.2f} none), "
              f"keys on {(key != X).mean():.3f}", flush=True)


if __name__ == "__main__":
    main()

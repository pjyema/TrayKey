# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Turns audio into the spectrogram the network reads, stored as bytes: features.py <set> [...]

README.md says where each set comes from and where it goes under TRAYKEY_DATASETS. What may not be learned from is left out here, so that no later
script can: the test pieces, works that are in a test set under another name, and recordings whose licence does not let a model learn from them.
"""
import csv
import io
import json
import re
import sys
import threading
import unicodedata
import zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
import soundfile
import soxr
import torch
import yaml

from corpora import DATASETS, FEATURES
from frontend import BINS, HOP, SR, Front, quantise

WORKERS = 6
# The composers of the sets that are scored.
CLASSICAL = re.compile(r"\b(bach|beethoven|brahms|cambini|dvo[rř][aá]k|faur[eé]|haydn|mozart|ravel|schubert|schumann|mo?ussorgsky|boccherini"
                       r"|berlioz|verdi|h[aä]ndel)\b|winterreise|gute nacht|moonlight sonata", re.IGNORECASE)
CLIP = 30                                           # seconds of FMA's clips


def decode(source):
    x, rate = soundfile.read(source, dtype="float32", always_2d=True)
    x = x.mean(1)
    return (soxr.resample(x, rate, SR, quality="HQ") if rate != SR else x).astype(np.float32)


def manifest(path):
    """The lines "audio | label" of a manifest, the audio relative to it."""
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if "|" in line and not line.startswith("#"):
            audio, label = (part.strip() for part in line.split("|")[:2])
            yield path.parent / audio, label


def semicolons(path):
    return list(csv.DictReader(open(path, encoding="utf-8-sig"), delimiter=";"))


def plain(text):
    text = unicodedata.normalize("NFD", text.lower())
    return " ".join(re.findall(r"[a-z0-9]+", re.sub(r"[\u0300-\u036f'\u2019]", "", text)))


def free(licence, source):
    """Whether a recording's own licence lets anyone train on it and share the result. An old commercial record is not free for being old."""
    name = licence.upper().replace(" ", "-").strip("-")
    return source != "commercial" and "NC" not in name and "ND" not in name and (name in ("CC0", "PD") or name.startswith("CC-BY"))


def composed():
    for audio, _ in manifest(DATASETS / "composed/manifest-train.txt"):
        yield audio.stem, audio, {}


def aam():
    """The pieces outside the 300 that judge the chords."""
    test = {audio.stem for audio, _ in manifest(DATASETS / "aam/manifest-sample.txt")}
    assert len(test) == 300
    archive = DATASETS / "aam/0001-1000-audio-mixes.zip"
    for name in sorted(zipfile.ZipFile(archive).namelist()):
        if Path(name).stem not in test:
            yield Path(name).stem, (archive, name), {}


def rubato():
    for r in semicolons(DATASETS / "rubato/metadata_versions.csv"):
        audio = DATASETS / f"rubato/01_RawData/wav_22050_mono/{r['filename']}.wav"
        labelled = (DATASETS / f"rubato/02_Annotations/ann_audio_chord/{r['filename']}.csv").exists()
        if free(r["license"], r["source"]) and audio.exists() and labelled:
            yield r["filename"], audio, dict(work=r["work_name_semantic"], licence=r["license"], origin=r["source"])


def musicnet():
    """Without the piano sonatas of Beethoven, which are BPSD's."""
    for r in csv.DictReader(open(DATASETS / "musicnet/metadata.csv", encoding="utf-8")):
        if not (r["composer"] == "Beethoven" and "Piano Sonata" in r["composition"]) and "Winterreise" not in r["composition"]:
            yield r["id"], DATASETS / f"musicnet/{r['id']}.flac", dict(work=f"{r['composer']}: {r['composition']}")


def slakh():
    """A piece's work is its title, as the Million Song Dataset gives it: one song may be there in several arrangements, under several artists."""
    rows = (line.rstrip("\n").split("<SEP>") for line in open(DATASETS / "slakh/unique_tracks.txt", encoding="utf-8"))
    songs = {track: (artist, title) for track, _, artist, title in rows}
    lines = Path(__file__).with_name("slakh-split.txt").read_text(encoding="utf-8").splitlines()
    apart = dict(line.split() for line in lines if not line.startswith("#"))
    for audio in sorted((DATASETS / "slakh").glob("*/Track*/mix.flac")):
        about = (audio.parent / "metadata.yaml").read_text()
        artist, title = songs[re.search(r"/(TR\w{16})/", about)[1]]
        stems = {k for k, v in yaml.safe_load(about)["stems"].items() if v.get("midi_saved")}
        assert stems <= {m.stem.removeprefix("MIDI-") for m in audio.parent.glob("MIDI-S*.mid")}, audio.parent
        side = apart.get(audio.parent.name)
        if side != "out" and not CLASSICAL.search(f"{artist} {title}"):
            yield audio.parent.name, audio, dict(work=plain(title), side=side)


def guitar():
    """Guitar-TECHS' two players of single chords, each heard twice: from the guitar's own output and through an amplifier."""
    for player in ("P1", "P2"):
        archive = DATASETS / f"guitar-techs/{player}_chords.zip"
        for name in sorted(zipfile.ZipFile(archive).namelist()):
            if m := re.fullmatch(rf"{player}_chords/audio/(directinput|micamp)/\1_(\w+)\.wav", name):
                yield f"{player}-{m[2]}-{m[1]}", (archive, name), {}


def may_teach():
    """-> whether an FMA track may be learned from, and what train-key's features.py meta wrote: FMA's artist of each track, and FMAKv2's two parts
    with the artists of the test one, under any name. Those artists may not, nor may the composers of the sets that are scored."""
    with zipfile.ZipFile(DATASETS / "fma/fma_metadata.zip") as z:
        rows = list(csv.reader(io.StringIO(z.read("fma_metadata/tracks.csv").decode("utf-8", "replace"))))
    column = {pair: i for i, pair in enumerate(zip(rows[0], rows[1]))}
    named = [column[pair] for pair in (("artist", "name"), ("album", "title"), ("track", "title"), ("track", "composer"))]
    words = {int(r[0]): " | ".join(r[i] for i in named) for r in rows[3:]}
    known = json.loads((FEATURES / "fma-meta.json").read_text())
    out = set(known["test_artists"])
    return (lambda track: known["artist"][str(track)] not in out and not CLASSICAL.search(words.get(track, ""))), known


def fmaktrain():
    """A piece's work is its artist."""
    may, known = may_teach()
    for audio, label in manifest(DATASETS / "fmakv2/manifest-train.txt"):
        if may(int(audio.stem)):
            yield audio.stem, audio, dict(label=label, work=f"artist {known['artist'][str(int(audio.stem))]}")


def beatport():
    """A piece's work is its title without the mix's name."""
    for audio, label in manifest(DATASETS / "beatport-edm-key/manifest-train.txt"):
        yield audio.stem, audio, dict(label=label, work=plain(re.sub(r"[(\[].*", "", audio.stem.split(" ", 1)[1])))


def fma():
    """FMA large's clips, without FMAKv2's songs."""
    may, known = may_teach()
    labelled, archive = {*known["train"], *known["test"]}, DATASETS / "fma/fma_large.zip"
    for name in sorted(zipfile.ZipFile(archive).namelist()):
        if name.endswith(".mp3") and int(Path(name).stem) not in labelled and may(int(Path(name).stem)):
            yield Path(name).stem, (archive, name), {}


local = threading.local()


def read(where):
    """-> samples, or None for a file that cannot be read, is silent or is under three seconds"""
    try:
        if isinstance(where, tuple):
            archives = local.__dict__.setdefault("archives", {})
            archive = archives.get(where[0]) or archives.setdefault(where[0], zipfile.ZipFile(where[0]))
            where = io.BytesIO(archive.read(where[1]))
        x = decode(where)
    except (RuntimeError, OSError, zipfile.BadZipFile):
        return None
    return x if len(x) >= 3 * SR and np.isfinite(x).all() and np.sqrt((x ** 2).mean()) > 1e-3 else None


@torch.inference_mode()
def spectrogram(front, x, block=3000, reach=8):
    """[frames, BINS] bytes, five minutes at a time, each with the neighbours its longest window reaches into"""
    count, x, parts = len(x) // HOP + 1, torch.from_numpy(x).cuda()[None], []
    for k in range(0, count, block):
        a = max(0, k - reach)
        y = quantise(front(x[:, a * HOP:(k + block + reach) * HOP]))[0]
        parts.append(y[:, k - a:k - a + min(block, count - k)])
    y = torch.cat(parts, 1).T.cpu().numpy()
    assert y.shape == (count, BINS)
    return y


def make(name):
    todo, table, offset, bad = list(globals()[name]()), [], 0, []
    front, made = Front().cuda().eval(), FEATURES / f"{name}.u8"
    with open(f"{made}.part", "wb") as f, ThreadPoolExecutor(WORKERS) as pool:
        for i in range(0, len(todo), 64):
            some = todo[i:i + 64]
            for (piece, _, more), x in zip(some, pool.map(read, [where for _, where, _ in some])):
                if x is None:
                    bad.append(piece)
                    continue
                y = spectrogram(front, x[:CLIP * SR] if name == "fma" else x)
                f.write(y.tobytes())
                table.append(dict(name=piece, offset=offset, frames=len(y), **more))
                offset += len(y)
    Path(f"{made}.part").replace(made)
    (FEATURES / f"{name}.json").write_text(json.dumps(dict(bad=bad, tracks=table), ensure_ascii=False), encoding="utf-8")
    print(f"{name}: {len(table)} pieces, {offset / 36000:.1f} h, {len(bad)} left out {bad[:12]}", flush=True)


if __name__ == "__main__":
    FEATURES.mkdir(parents=True, exist_ok=True)
    for s in sys.argv[1:]:
        make(s)

# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Turns audio into the two spectrograms the networks read, stored as bytes: PitchNet's, and FineNet's VQT with each frame's peak.

    features.py meta <fma_metadata.zip> <FMAKv2 train manifest> <FMAKv2 test manifest>
    features.py songs fmaktrain <manifest>        a labelled corpus: "path | key" lines, whole songs
    features.py clips fmalarge <fma_large.zip>    FMA large's 30 s clips, read inside the zip; no labels

FMAKv2 and Beatport EDM Key come from tools/datasets/; fma_metadata.zip and fma_large.zip from https://github.com/mdeff/fma.
"""
import argparse
import csv
import io
import json
import re
import threading
import zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
import soundfile
import soxr
import torch

from corpora import FEATURES, FINE_HOP
from frontend import HOP, N1, SR, FrontEnd, quantise
from networks import fine_spectrogram


def decode(source) -> np.ndarray:
    x, rate = soundfile.read(source, dtype="float32", always_2d=True)
    x = x.mean(1)
    return (soxr.resample(x, rate, SR, quality="HQ") if rate != SR else x).astype(np.float32)


# Clips whose artist is one of FMAKv2-test's under a name the credits do not tell: three found by comparing the audio, one by its titles.
OTHER_NAMES = (117301, 118735, 124537, 12190)
CREDITS = re.compile(r"\s*(?:/|,|;|&|\+|\(|\)|\[|\]|\bw/|\bfeat(?:uring)?\b\.?|\bft\b\.?|\bvs\b\.?|\bremix(?:es|ed by)\b|\bwith\b|\band\b)\s*",
                     re.IGNORECASE)


def credited(name: str) -> set[str]:
    """Everyone an artist's name credits, the whole of it included: "Xiu Xiu w/ Kristin Hersh" is also Xiu Xiu and Kristin Hersh."""
    names = {re.sub(r"^the |[^\w ]", "", part.strip().lower()).strip() for part in (name, *CREDITS.split(name))}
    return {n for n in names if len(n) > 2}


class Writer:
    """Writes a corpus's five files under temporary names, and gives them their own only once all of it is there."""

    def __init__(self, name):
        self.paths = [FEATURES / f"{name}.u8", FEATURES / f"fine-{name}.u8", FEATURES / f"fine-{name}.peak"]
        self.files = [open(f"{p}.part", "wb") for p in self.paths]
        self.tables, self.offsets, self.name, self.bad = ([], []), [0, 0], name, []
        self.front_end, self.vqt = FrontEnd().cuda().eval(), fine_spectrogram().cuda().eval()

    def add(self, batch):
        """batch: (name, label, samples) of one length."""
        x = torch.from_numpy(np.stack([y for _, _, y in batch])).cuda()
        own = self._own(x)
        vqt, peak = self._fine(x)
        for f, a in zip(self.files, (own, vqt, peak)):
            f.write(np.ascontiguousarray(a).tobytes())
        for name, label, y in batch:
            for i, a in enumerate((own, vqt)):
                self.tables[i].append(dict(name=name, label=label, offset=self.offsets[i], frames=a.shape[1], samples=len(y)))
                self.offsets[i] += a.shape[1]

    def _own(self, x):
        count, parts = (x.shape[1] - N1) // HOP + 1, []
        for i in range(0, count, 3000):                             # ten minutes at a time
            n = min(3000, count - i)
            parts.append(quantise(self.front_end(x[:, i * HOP:i * HOP + (n - 1) * HOP + N1])).transpose(1, 2).cpu())
        return torch.cat(parts, 1).numpy()

    def _fine(self, x):
        parts, block, pad = [], FINE_HOP * 8192, FINE_HOP * 40
        for i in range(0, x.shape[1], block):
            low, high = max(0, i - pad), min(x.shape[1], i + block + pad)
            m = self.vqt(x[:, low:high], "Magnitude", "librosa")
            start = (i - low) // FINE_HOP
            parts.append(20 * torch.log10(m.clamp_min(1e-5))[..., start:start + 8192 if high < x.shape[1] else None])
        q = ((torch.cat(parts, 2) + 90) * 2).round().clamp(0, 255).byte().transpose(1, 2)
        padded = torch.nn.functional.pad(x.abs(), (0, q.shape[1] * FINE_HOP - x.shape[1]))
        return q.cpu().numpy(), padded.reshape(len(x), -1, FINE_HOP).amax(2).cpu().numpy()

    def close(self):
        for f, p in zip(self.files, self.paths):
            f.close()
            Path(f"{p}.part").replace(p)
        for prefix, tracks in zip(("", "fine-"), self.tables):
            (FEATURES / f"{prefix}{self.name}.json").write_text(json.dumps(dict(bad=self.bad, tracks=tracks), ensure_ascii=False), encoding="utf-8")
        print(f"{self.name}: {len(self.tables[0])} files, {len(self.bad)} left out {self.bad[:20]}")


def meta(args):
    """tracks.csv has two header rows and a name row; the columns wanted are (artist, id) and (artist, name)."""
    with zipfile.ZipFile(args.zip) as z:
        rows = csv.reader(io.TextIOWrapper(z.open("fma_metadata/tracks.csv"), "utf-8"))
        top, sub, _ = next(rows), next(rows), next(rows)
        columns = list(zip(top, sub))
        by_id, by_name = columns.index(("artist", "id")), columns.index(("artist", "name"))
        artist, name = {}, {}
        for row in rows:
            artist[row[0]], name[row[by_id]] = row[by_id], row[by_name]

    def ids(manifest):
        lines = Path(manifest).read_text(encoding="utf-8-sig").splitlines()
        return [int(re.sub(r"\D", "", Path(line.split("|")[0].strip()).stem)) for line in lines if "|" in line and not line.startswith("#")]

    train, test = ids(args.train), ids(args.test)
    test_artists = {artist[str(i)] for i in test}
    names = set().union(*(credited(name[a]) for a in test_artists))
    test_artists |= {a for a in name if credited(name[a]) & names} | {artist[str(i)] for i in OTHER_NAMES}
    (FEATURES / "fma-meta.json").write_text(json.dumps(dict(artist=artist, train=train, test=test, test_artists=sorted(test_artists))))
    theirs = sum(artist[str(i)] in test_artists for i in train)
    print(f"{len(train)} training songs, {theirs} of them by the test part's artists, who go by {len(test_artists)} ids")


def songs(args):
    root, items = Path(args.manifest).parent, []
    for line in Path(args.manifest).read_text(encoding="utf-8-sig").splitlines():
        if "|" in line and not line.startswith("#"):
            items.append([s.strip() for s in line.split("|")][:2])

    def read(item):
        try:
            return decode(str(root / item[0]))
        except Exception:                                           # a file libsndfile cannot read is left out, and named
            return None

    out = Writer(args.name)
    with ThreadPoolExecutor(12) as pool, torch.inference_mode():
        for i in range(0, len(items), 64):
            for (path, label), x in zip(items[i:i + 64], pool.map(read, items[i:i + 64])):
                if x is None or len(x) < 3 * SR:
                    out.bad.append(path)
                else:
                    out.add([(Path(path).stem, label, x)])
    out.close()


def clips(args):
    known = json.loads((FEATURES / "fma-meta.json").read_text())
    labelled, test_artists, local = set(known["train"]) | set(known["test"]), set(known["test_artists"]), threading.local()

    def wanted(n):
        return n.endswith(".mp3") and int(Path(n).stem) not in labelled and known["artist"][str(int(Path(n).stem))] not in test_artists

    items = sorted(n for n in zipfile.ZipFile(args.zip).namelist() if wanted(n))

    def read(n):
        try:
            if not hasattr(local, "zip"):
                local.zip = zipfile.ZipFile(args.zip)
            x = decode(io.BytesIO(local.zip.read(n)))[:30 * SR]
            return x if len(x) >= 20 * SR and np.sqrt((x ** 2).mean()) > 1e-3 and np.isfinite(x).all() else None
        except Exception:
            return None

    out = Writer(args.name)
    with ThreadPoolExecutor(14) as pool, torch.inference_mode():
        for i in range(0, len(items), 128):
            groups = {}                                             # clips of one length go through the GPU together
            for n, x in zip(items[i:i + 128], pool.map(read, items[i:i + 128])):
                if x is None:
                    out.bad.append(n)
                else:
                    groups.setdefault(len(x), []).append((Path(n).stem, "", x))
            for group in groups.values():
                for j in range(0, len(group), 16):
                    out.add(group[j:j + 16])
    out.close()


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    commands = p.add_subparsers(required=True)
    for f, arguments in ((meta, ("zip", "train", "test")), (songs, ("name", "manifest")), (clips, ("name", "zip"))):
        c = commands.add_parser(f.__name__)
        c.set_defaults(run=f)
        for a in arguments:
            c.add_argument(a)
    FEATURES.mkdir(parents=True, exist_ok=True)
    parsed = p.parse_args()
    parsed.run(parsed)

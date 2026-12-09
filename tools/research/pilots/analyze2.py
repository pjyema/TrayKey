# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Second-round pilot analysis: fractional-pitch ensemble, madmom solo and fused, learned second stage, GS+ truth.

    xenv/Scripts/python.exe analyze2.py <pilot cache folder> <GiantSteps+ new_annotations folder> [--no-madmom]

Reads the caches under the first folder (gs, gtzan, and their -madmom folders) and the labels from the second (the
unzipped new_annotations folder of GiantSteps+, Zenodo 4153506).
"""
from __future__ import annotations

import glob
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from common import bootstrap_delta, key_index, mirex, relation, relative, summarize  # noqa: E402
from analyze import fusion_features, template_scores, EPS  # noqa: E402

folders = [a for a in sys.argv[1:] if not a.startswith("--")]
if len(folders) != 2:
    sys.exit("usage: analyze2.py <pilot cache folder> <GiantSteps+ new_annotations folder> [--no-madmom]")
PILOT, GSPLUS = folders


def gsplus_labels():
    out = {}
    for f in glob.glob(os.path.join(GSPLUS, "*.json")):
        j = json.load(open(f, encoding="utf-8"))
        keys = j["key"] if isinstance(j["key"], list) else [j["key"]]
        if len(keys) != 1:
            continue
        k = key_index(keys[0]) if keys[0] else None
        if k is None:
            continue
        out[j["id"]] = (k, j.get("confidence"))
    return out


def load(name, madmom=True):
    rows = []
    for f in sorted(glob.glob(os.path.join(PILOT, name, "*.npz"))):
        d = np.load(f)
        r = {k: d[k] for k in d.files}
        r["name"] = os.path.basename(f)[:-4]
        mf = os.path.join(PILOT, name + "-madmom", os.path.basename(f))
        if madmom:
            if not os.path.exists(mf):
                continue
            r["p_madmom"] = np.load(mf)["p_madmom"]
        rows.append(r)
    return rows


def lp(p):
    return np.log(np.asarray(p) + EPS)


def M(truth, preds, sym=False):
    return np.array([mirex(t, p, sym) for t, p in zip(truth, preds)])


def report(truth, variants, base_key="S-KEY one pass", label=""):
    mb = M(truth, variants[base_key])
    for name, preds in variants.items():
        d, lo, hi = bootstrap_delta(mb, M(truth, preds))
        extra = "" if name == base_key else f"  delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}]"
        print(summarize(truth, preds, f"{label}{name}") + extra)


def one_pass_variants(rows, w_madmom=1.0):
    frac = ["p_detune-25", "p_base", "p_detune+25"]
    v = {
        "S-KEY one pass": [int(np.argmax(r["p_base"])) for r in rows],
        "S-KEY fractional ensemble (log -25/0/+25)": [int(np.argmax(sum(lp(r[x]) for x in frac))) for r in rows],
        "S-KEY tuning-corrected (librosa estimate)": [int(np.argmax(r["p_tuned"])) for r in rows],
    }
    if "p_madmom" in rows[0]:
        v["madmom one pass"] = [int(np.argmax(r["p_madmom"])) for r in rows]
        v["S-KEY + madmom (log-linear, w=%.2f)" % w_madmom] = [int(np.argmax(lp(r["p_base"]) + w_madmom * lp(r["p_madmom"]))) for r in rows]
        v["S-KEY fractional + madmom"] = [int(np.argmax(sum(lp(r[x]) for x in frac) / 3 + w_madmom * lp(r["p_madmom"]))) for r in rows]
    return v


def complementarity(truth, a, b, na, nb):
    ea = np.array([t == p for t, p in zip(truth, a)])
    eb = np.array([t == p for t, p in zip(truth, b)])
    print(f"   {na} exact {ea.mean():.1%}, {nb} exact {eb.mean():.1%}, either {np.mean(ea | eb):.1%}, both {np.mean(ea & eb):.1%}, "
          f"agree {np.mean(np.array(a) == np.array(b)):.1%}")


def feats(r, use_madmom):
    F = fusion_features(r)  # log S-KEY, log S-KEY harm, log S-KEY tuned, temperley, bass tonic, bass hist, chroma tonic
    frac = sum(lp(r[x]) for x in ("p_detune-25", "p_base", "p_detune+25")) / 3
    cols = [F[:, 0], frac, F[:, 3], F[:, 4], F[:, 5], F[:, 6]]
    names = ["log S-KEY", "log S-KEY fractional", "temperley", "bass tonic", "bass hist", "chroma tonic"]
    if use_madmom:
        cols.append(lp(r["p_madmom"]))
        names.append("log madmom")
    # mode indicator lets the model learn a prior; kept separate so it can be dropped to test prior leakage
    cols.append(np.array([0.0] * 12 + [1.0] * 12))
    names.append("minor")
    return np.stack(cols, axis=1), names


def fit_clogit(rows, truth, use, use_madmom, iters=4000, lam=1e-3):
    X = np.stack([feats(r, use_madmom)[0][:, use] for r in rows])
    y = np.array(truth)
    mu, sd = X.reshape(-1, X.shape[2]).mean(0), X.reshape(-1, X.shape[2]).std(0) + EPS
    Xn = (X - mu) / sd
    w = np.zeros(X.shape[2])
    w[0] = 1.0
    for _ in range(iters):
        s = Xn @ w
        s -= s.max(axis=1, keepdims=True)
        p = np.exp(s)
        p /= p.sum(axis=1, keepdims=True)
        g = (np.einsum("nk,nkf->f", p, Xn) - Xn[np.arange(len(y)), y].sum(0)) / len(y) + lam * w
        w -= 0.05 * g
    return w, mu, sd


def apply_clogit(rows, model, use, use_madmom):
    w, mu, sd = model
    X = (np.stack([feats(r, use_madmom)[0][:, use] for r in rows]) - mu) / sd
    return [int(np.argmax(x @ w)) for x in X]


def main():
    labels = gsplus_labels()
    want_mm = "--no-madmom" not in sys.argv
    corpora = {"gs": load("gs", want_mm), "gtzan": load("gtzan", want_mm)}
    corpora = {k: v for k, v in corpora.items() if v}
    has_mm = all("p_madmom" in v[0] for v in corpora.values())
    for name, rows in corpora.items():
        truth = [int(r["key"]) for r in rows]
        print("\n" + "=" * 110 + f"\n{name}: {len(rows)} tracks (one pass, original labels)\n" + "=" * 110)
        v = one_pass_variants(rows)
        report(truth, v)
        if "p_madmom" in rows[0]:
            complementarity(truth, v["S-KEY one pass"], v["madmom one pass"], "S-KEY", "madmom")
            for w in (0.25, 0.5, 0.75, 1.0, 1.5):
                preds = [int(np.argmax(lp(r["p_base"]) + w * lp(r["p_madmom"]))) for r in rows]
                print(f"   fusion weight {w:4.2f}: MIREX {M(truth, preds).mean():.3f} exact {np.mean([t == p for t, p in zip(truth, preds)]):.3f}")
            errs = {}
            for t, p in zip(truth, v["madmom one pass"]):
                errs[relation(t, p)] = errs.get(relation(t, p), 0) + 1
            print("   madmom error classes:", errs)
        if name == "gs":
            sel = [i for i, r in enumerate(rows) if r["name"].split(".")[0] in labels]
            t2 = [labels[rows[i]["name"].split(".")[0]][0] for i in sel]
            print(f"\n{name} against GiantSteps+ single-key labels ({len(sel)} tracks):")
            report(t2, {k: [p[i] for i in sel] for k, p in v.items()}, label="GS+ ")
            changed = sum(labels[rows[i]["name"].split(".")[0]][0] != truth[i] for i in sel)
            print(f"   labels that differ from the original: {changed} of {len(sel)}")
    if len(corpora) == 2:
        names = list(corpora)
        for use_mm in ([False, True] if has_mm else [False]):
            _, fnames = feats(corpora[names[0]][0], use_mm)
            sets = {
                "S-KEY + fractional": [0, 1],
                "S-KEY + chroma/bass tonic features": [0, 2, 3, 4, 5],
                "all features, no mode prior": list(range(len(fnames) - 1)),
                "all features + mode prior": list(range(len(fnames))),
            }
            if use_mm:
                sets["S-KEY + madmom"] = [0, fnames.index("log madmom")]
            print("\n" + "=" * 110 + f"\nLearned second stage, cross-corpus (madmom features: {use_mm})\n" + "=" * 110)
            for tr, te in ((names[0], names[1]), (names[1], names[0])):
                rtr, rte = corpora[tr], corpora[te]
                ttr = [int(r["key"]) for r in rtr]
                tte = [int(r["key"]) for r in rte]
                base = [int(np.argmax(r["p_base"])) for r in rte]
                mb = M(tte, base)
                print(f"-- train {tr} ({len(rtr)}), test {te} ({len(rte)}): S-KEY alone MIREX {mb.mean():.3f}")
                for sname, use in sets.items():
                    model = fit_clogit(rtr, ttr, use, use_mm)
                    pred = apply_clogit(rte, model, use, use_mm)
                    d, lo, hi = bootstrap_delta(mb, M(tte, pred))
                    wts = {fnames[i]: round(float(x), 2) for i, x in zip(use, model[0])}
                    print(f"   {sname:38s} MIREX {M(tte, pred).mean():.3f} delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}]  w={wts}")


if __name__ == "__main__":
    main()

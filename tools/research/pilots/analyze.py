# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Analyses over the cached pilot features. One pass per track unless a section says otherwise.

    xenv/Scripts/python.exe analyze.py <cacheA> <nameA> [<cacheB> <nameB> ...]
"""
from __future__ import annotations

import glob
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from common import bootstrap_delta, mirex, relation, relative, summarize  # noqa: E402

TEMPERLEY_MAJ = np.array([5.0, 2.0, 3.5, 2.0, 4.5, 4.0, 2.0, 4.5, 2.0, 3.5, 1.5, 4.0])
TEMPERLEY_MIN = np.array([5.0, 2.0, 3.5, 4.5, 2.0, 4.0, 2.0, 4.5, 3.5, 2.0, 1.5, 4.0])
EPS = 1e-6


def load(cache):
    rows = []
    for f in sorted(glob.glob(os.path.join(cache, "*.npz"))):
        d = np.load(f)
        rows.append({k: d[k] for k in d.files} | {"name": os.path.basename(f)[:-4]})
    return rows


def template_scores(chroma, maj=TEMPERLEY_MAJ, mn=TEMPERLEY_MIN):
    c = (chroma - chroma.mean()) / (chroma.std() + EPS)
    out = np.zeros(24)
    for r in range(12):
        for m, prof in ((0, maj), (12, mn)):
            p = np.roll(prof, r)
            p = (p - p.mean()) / p.std()
            out[r + m] = float((c * p).mean())
    return out


def tonic(i):
    return i % 12


def mirex_arr(truths, preds, sym=False):
    return np.array([mirex(t, p, sym) for t, p in zip(truths, preds)])


def section(title):
    print("\n" + "=" * 100 + f"\n{title}\n" + "=" * 100)


def basic(rows, name):
    truths = [int(r["key"]) for r in rows]
    base = [int(np.argmax(r["p_base"])) for r in rows]
    print(summarize(truths, base, f"{name}: S-KEY one pass"))
    rel = {}
    for t, p in zip(truths, base):
        rel[relation(t, p)] = rel.get(relation(t, p), 0) + 1
    print("   error classes:", rel)
    return truths, base


def tuning_section(rows, name, truths, base):
    tun = np.array([float(r["tuning"]) * 100 for r in rows])
    a = np.abs(tun)
    print(f"{name}: tuning estimate (cents): median |dev| {np.median(a):.1f}; "
          f">=10c {np.mean(a >= 10):.1%}, >=20c {np.mean(a >= 20):.1%}, >=30c {np.mean(a >= 30):.1%}, >=40c {np.mean(a >= 40):.1%}")
    tuned = [int(np.argmax(r["p_tuned"])) for r in rows]
    print(summarize(truths, tuned, f"{name}: tuning-corrected one pass"))
    mb, mt = mirex_arr(truths, base), mirex_arr(truths, tuned)
    d, lo, hi = bootstrap_delta(mb, mt)
    print(f"   delta MIREX tuned-base {d:+.4f} [95% {lo:+.4f}, {hi:+.4f}]  tracks changed: {sum(b != t for b, t in zip(base, tuned))}")
    for lo_c, hi_c in ((0, 10), (10, 20), (20, 30), (30, 51)):
        sel = (a >= lo_c) & (a < hi_c)
        if sel.sum():
            print(f"   |tuning| {lo_c:2d}-{hi_c:2d}c: n={sel.sum():4d} base MIREX {mb[sel].mean():.3f} -> tuned {mt[sel].mean():.3f}")
    # gated correction: only correct when |tuning| >= threshold
    for thr in (10, 15, 20, 25):
        gated = [t if abs(x) >= thr else b for b, t, x in zip(base, tuned, tun)]
        mg = mirex_arr(truths, gated)
        d, lo, hi = bootstrap_delta(mb, mg)
        print(f"   gated at {thr}c: MIREX {mg.mean():.3f} delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}]")
    for tag in ("p_detune+25", "p_detune-25", "p_detune+50"):
        det = [int(np.argmax(r[tag])) for r in rows]
        rel = {}
        for t, p in zip(truths, det):
            rel[relation(t, p)] = rel.get(relation(t, p), 0) + 1
        print(summarize(truths, det, f"{name}: detuned {tag[8:]} cents"), " classes:", rel)


def hpss_section(rows, name, truths, base):
    mb = mirex_arr(truths, base)
    for tag in ("p_harm1", "p_harm3"):
        h = [int(np.argmax(r[tag])) for r in rows]
        mh = mirex_arr(truths, h)
        d, lo, hi = bootstrap_delta(mb, mh)
        print(summarize(truths, h, f"{name}: harmonic part ({tag[6:]})") + f"  delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}]")
    # averaging raw and harmonic probabilities
    avg = [int(np.argmax(np.log(r["p_base"] + EPS) + np.log(r["p_harm1"] + EPS))) for r in rows]
    print(summarize(truths, avg, f"{name}: log-avg raw + harmonic"))


def topk_section(rows, name, truths):
    ranks = []
    for r, t in zip(rows, truths):
        order = np.argsort(-r["p_base"])
        ranks.append(int(np.where(order == t)[0][0]))
    ranks = np.array(ranks)
    print(f"{name}: truth rank in S-KEY one pass: top1 {np.mean(ranks == 0):.1%}, top2 {np.mean(ranks <= 1):.1%}, "
          f"top3 {np.mean(ranks <= 2):.1%}, top5 {np.mean(ranks <= 4):.1%}")
    top1 = [int(np.argmax(r["p_base"])) for r in rows]
    rel_hit = np.mean([relative(p) == t for p, t in zip(top1, truths)])
    print(f"   truth is the relative of top1: {rel_hit:.1%}; key signature (camelot number) right: "
          f"{np.mean([(p == t) or (relative(p) == t) for p, t in zip(top1, truths)]):.1%}")


def features_for_pair(r, a, b, chroma_tag=""):
    """Features that separate key a from key b (usually a relative pair): positive favours a."""
    pa, pb = r["p_base"][a], r["p_base"][b]
    bass = r["bass" + chroma_tag] / (r["bass" + chroma_tag].sum() + EPS)
    hist = r["basshist" + chroma_tag] / (r["basshist" + chroma_tag].sum() + EPS)
    chroma = r["chroma" + chroma_tag] / (r["chroma" + chroma_tag].sum() + EPS)
    ta, tb = tonic(a), tonic(b)

    def leading(k):  # raised seventh of a minor key: a strong minor cue; zero feature for majors
        return chroma[(tonic(k) + 11) % 12] if k >= 12 else 0.0

    tem = template_scores(r["chroma" + chroma_tag])
    return np.array([
        np.log(pa + EPS) - np.log(pb + EPS),
        bass[ta] - bass[tb],
        hist[ta] - hist[tb],
        chroma[ta] - chroma[tb],
        leading(a) - leading(b),
        tem[a] - tem[b],
        np.log(r["p_harm1"][a] + EPS) - np.log(r["p_harm1"][b] + EPS),
    ])


FEATURE_NAMES = ["logit skey", "bass chroma tonic", "bass hist tonic", "chroma tonic", "leading tone", "temperley", "logit skey harm"]


def relative_arbiter(train_rows, test_rows, name, chroma_tag="_h"):
    from sklearn.linear_model import LogisticRegression

    def pairs(rows):
        X, y = [], []
        for r in rows:
            t = int(r["key"])
            top = int(np.argmax(r["p_base"]))
            rel = relative(top)
            if t in (top, rel):
                X.append(features_for_pair(r, top, rel, chroma_tag))
                y.append(1 if t == top else 0)
        return np.array(X), np.array(y)

    Xtr, ytr = pairs(train_rows)
    clf = LogisticRegression(C=1.0, max_iter=1000).fit(Xtr, ytr)
    truths = [int(r["key"]) for r in test_rows]
    base = [int(np.argmax(r["p_base"])) for r in test_rows]
    new = []
    for r, b in zip(test_rows, base):
        rel = relative(b)
        p_top = clf.predict_proba(features_for_pair(r, b, rel, chroma_tag)[None, :])[0, 1]
        new.append(b if p_top >= 0.5 else rel)
    mb, mn = mirex_arr(truths, base), mirex_arr(truths, new)
    d, lo, hi = bootstrap_delta(mb, mn)
    print(summarize(truths, new, f"{name}: + relative arbiter") + f"  delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}] switched {sum(a != b for a, b in zip(base, new))}")
    print("   weights:", {n: round(float(w), 2) for n, w in zip(FEATURE_NAMES, clf.coef_[0])}, "bias", round(float(clf.intercept_[0]), 2),
          f"train pairs {len(ytr)} (top1 right {ytr.mean():.0%})")
    return clf


def fusion_features(r, chroma_tag="_h"):
    """Per-candidate features for a 24-way conditional-logit re-ranker (weights shared across keys)."""
    ls = np.log(r["p_base"] + EPS)
    lh = np.log(r["p_harm1"] + EPS)
    lt = np.log(r["p_tuned"] + EPS)
    tem = template_scores(r["chroma" + chroma_tag])
    bass = r["bass" + chroma_tag] / (r["bass" + chroma_tag].sum() + EPS)
    hist = r["basshist" + chroma_tag] / (r["basshist" + chroma_tag].sum() + EPS)
    chroma = r["chroma" + chroma_tag] / (r["chroma" + chroma_tag].sum() + EPS)
    F = np.zeros((24, 7))
    for k in range(24):
        t = tonic(k)
        F[k] = [ls[k], lh[k], lt[k], tem[k], bass[t], hist[t], chroma[t]]
    return F


def conditional_logit(train_rows, test_rows, name, use=(0, 1, 2, 3, 4, 5, 6)):
    """Softmax over 24 candidates of w.f(k), w fitted by gradient descent on the training rows."""
    use = list(use)
    Ftr = np.stack([fusion_features(r)[:, use] for r in train_rows])
    ytr = np.array([int(r["key"]) for r in train_rows])
    mu, sd = Ftr.reshape(-1, len(use)).mean(0), Ftr.reshape(-1, len(use)).std(0) + EPS
    Ftr = (Ftr - mu) / sd
    w = np.zeros(len(use))
    w[0] = 1.0
    lr, lam = 0.05, 1e-3
    for _ in range(3000):
        s = Ftr @ w
        s -= s.max(axis=1, keepdims=True)
        p = np.exp(s)
        p /= p.sum(axis=1, keepdims=True)
        grad = (np.einsum("nk,nkf->f", p, Ftr) - Ftr[np.arange(len(ytr)), ytr].sum(0)) / len(ytr) + lam * w
        w -= lr * grad
    Fte = (np.stack([fusion_features(r)[:, use] for r in test_rows]) - mu) / sd
    pred = list(np.argmax(Fte @ w, axis=1))
    truths = [int(r["key"]) for r in test_rows]
    base = [int(np.argmax(r["p_base"])) for r in test_rows]
    d, lo, hi = bootstrap_delta(mirex_arr(truths, base), mirex_arr(truths, pred))
    names = ["log S-KEY", "log S-KEY harm", "log S-KEY tuned", "temperley", "bass tonic", "bass hist", "chroma tonic"]
    print(summarize(truths, pred, f"{name}: conditional logit") + f"  delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}]")
    print("   weights:", {names[i]: round(float(x), 2) for i, x in zip(use, w)})


def aggregation(rows, name):
    """Temporal accumulation of the live 15 s windows: the answer after the last window, three rules."""
    truths = [int(r["key"]) for r in rows]
    results = {}
    for rule in ("sum p", "sum log p", "sum log p (tau 3)", "hmm stay .95", "one pass"):
        preds = []
        for r in rows:
            W = r["p_windows"]
            if rule == "one pass":
                preds.append(int(np.argmax(r["p_base"])))
                continue
            if rule == "sum p":
                acc = W.sum(0)
            elif rule == "sum log p":
                acc = np.log(W + EPS).sum(0)
            elif rule == "sum log p (tau 3)":
                acc = (np.log(W + EPS) / 3.0).sum(0)
            else:  # forward algorithm, uniform change to any other key
                stay = 0.95
                alpha = np.full(24, 1 / 24)
                T = np.full((24, 24), (1 - stay) / 23)
                np.fill_diagonal(T, stay)
                for p in W:
                    alpha = (alpha @ T) * (p + EPS)
                    alpha /= alpha.sum()
                acc = alpha
            preds.append(int(np.argmax(acc)))
        results[rule] = preds
        print(summarize(truths, preds, f"{name}: windows, {rule}"))
    # majority over time of the running arg-max (roughly what 'displayed longest' measures, without hysteresis)
    preds = []
    for r in rows:
        W = r["p_windows"]
        running = np.cumsum(W, axis=0)
        shown = np.argmax(running, axis=1)
        preds.append(int(np.bincount(shown, minlength=24).argmax()))
    print(summarize(truths, preds, f"{name}: windows, sum p, displayed longest"))


def main():
    args = sys.argv[1:]
    corpora = [(load(args[i]), args[i + 1]) for i in range(0, len(args), 2)]
    for rows, name in corpora:
        section(f"{name}: {len(rows)} tracks")
        truths, base = basic(rows, name)
        tuning_section(rows, name, truths, base)
        hpss_section(rows, name, truths, base)
        topk_section(rows, name, truths)
        aggregation(rows, name)
    if len(corpora) >= 2:
        section("Cross-corpus: train on one, test on the other (no test track is ever seen in training)")
        for i, (tr, trn) in enumerate(corpora):
            for j, (te, ten) in enumerate(corpora):
                if i == j:
                    continue
                print(f"\n-- train {trn}, test {ten}")
                relative_arbiter(tr, te, ten)
                conditional_logit(tr, te, ten)
                conditional_logit(tr, te, ten + " [S-KEY + chroma only]", use=(0, 3, 4, 5, 6))
                conditional_logit(tr, te, ten + " [S-KEY + tuned + harm]", use=(0, 1, 2))


if __name__ == "__main__":
    main()

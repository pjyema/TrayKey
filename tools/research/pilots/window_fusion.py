# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
Window-level (15 s) fusion as a live proxy: S-KEY's live windows and madmom's, at the same end times.

    xenv/Scripts/python.exe window_fusion.py <pilot cache folder> <corpus: gs | gtzan>
"""
import sys, os, glob
sys.path.insert(0, os.path.dirname(__file__))
import numpy as np
from common import mirex, bootstrap_delta, summarize
if len(sys.argv) != 3:
    sys.exit("usage: window_fusion.py <pilot cache folder> <corpus: gs | gtzan>")
PILOT, name = sys.argv[1], sys.argv[2]
EPS = 1e-6
def lp(p): return np.log(np.asarray(p) + EPS)
rows = []
for f in sorted(glob.glob(os.path.join(PILOT, name, '*.npz'))):
    w = os.path.join(PILOT, name + '-mmwin', os.path.basename(f))
    if not os.path.exists(w): continue
    a, b = np.load(f), np.load(w)
    if len(b['window_ends']) == 0: continue
    ends_s = list(np.round(a['window_ends'], 3))
    pairs = []
    for e, pm in zip(b['window_ends'], b['p_madmom_windows']):
        if round(float(e), 3) in ends_s:
            pairs.append((a['p_windows'][ends_s.index(round(float(e), 3))], pm))
    if pairs: rows.append((int(a['key']), pairs))
T = [k for k, _ in rows]
# 1) every window scored on its own
wt = [k for k, pr in rows for _ in pr]
ws = [int(np.argmax(ps)) for _, pr in rows for ps, _ in pr]
wm = [int(np.argmax(pm)) for _, pr in rows for _, pm in pr]
wf = [int(np.argmax(lp(ps) + lp(pm))) for _, pr in rows for ps, pm in pr]
print(f'{name}: {len(rows)} tracks, {len(wt)} non-overlapping 15 s windows, each scored alone')
base = np.array([mirex(t, p) for t, p in zip(wt, ws)])
for lab, p in (('S-KEY window', ws), ('madmom window', wm), ('fused window', wf)):
    d, lo, hi = bootstrap_delta(base, np.array([mirex(t, q) for t, q in zip(wt, p)]))
    print('  ' + summarize(wt, p, lab), f' {d:+.4f} [{lo:+.4f}, {hi:+.4f}]')
# 2) accumulated over the track like the tracker's sum of probabilities (fused per window, then summed)
acc_s = [int(np.argmax(sum(ps for ps, _ in pr))) for _, pr in rows]
def fused_prob(ps, pm):
    s = lp(ps) + lp(pm); s = np.exp(s - s.max()); return s / s.sum()
acc_f = [int(np.argmax(sum(fused_prob(ps, pm) for ps, pm in pr))) for _, pr in rows]
base = np.array([mirex(t, p) for t, p in zip(T, acc_s)])
print(f'{name}: accumulated over the track (sum of per-window distributions)')
for lab, p in (('S-KEY windows summed', acc_s), ('fused windows summed', acc_f)):
    d, lo, hi = bootstrap_delta(base, np.array([mirex(t, q) for t, q in zip(T, p)]))
    print('  ' + summarize(T, p, lab), f' {d:+.4f} [{lo:+.4f}, {hi:+.4f}]')

# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
S-KEY over -25/0/+25 cent views of each track: pick one view, or average them (docs/research/key.md).

    xenv/Scripts/python.exe fractional.py <pilot cache folder, e.g. %USERPROFILE%\\datasets\\_pilot\\gs>
"""
import numpy as np, glob, sys, os
sys.path.insert(0, os.path.dirname(__file__))
from common import mirex, summarize, bootstrap_delta
cache = sys.argv[1]
rows = [np.load(f) for f in sorted(glob.glob(os.path.join(cache, '*.npz')))]
T = [int(r['key']) for r in rows]
def M(preds): return np.array([mirex(t, p) for t, p in zip(T, preds)])
base = [int(r['p_base'].argmax()) for r in rows]
views = ['p_detune-25', 'p_base', 'p_detune+25']
def ent(p): p = p + 1e-9; return -(p * np.log(p)).sum()
sel_conf = [int(r[max(views, key=lambda v: r[v].max())].argmax()) for r in rows]
sel_ent = [int(r[min(views, key=lambda v: ent(r[v]))].argmax()) for r in rows]
avg = [int(sum(r[v] for v in views).argmax()) for r in rows]
lavg = [int(sum(np.log(r[v] + 1e-6) for v in views).argmax()) for r in rows]
oracle = [max((int(r[v].argmax()) for v in views), key=lambda p, t=t: mirex(t, p)) for r, t in zip(rows, T)]
mb = M(base)
for name, p in [('base (0c)', base), ('pick max-confidence of -25/0/+25', sel_conf), ('pick min-entropy of -25/0/+25', sel_ent),
                ('average probs -25/0/+25', avg), ('average log-probs -25/0/+25', lavg), ('oracle best of the three', oracle)]:
    d, lo, hi = bootstrap_delta(mb, M(p))
    print(summarize(T, p, name), f" delta {d:+.4f} [{lo:+.4f}, {hi:+.4f}]")

# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Makes drums.npy, 400 drum tracks of 24 s, no two alike, as stored spectrograms [track, frame, bin]: drums.py

train.py --drums lays one over some of the windows, so that the network learns to hear the chords behind a kit. Every sound is made here: a kick, a
snare and a tom with a tone in them in half of the tracks, the same hits of shaped noise alone in the other half, a hat and a ride of noise.
"""
import numpy as np
import torch

from corpora import FEATURES
from frontend import SR, Front, quantise

TRACKS, SECONDS, FRAMES = 400, 24.5, 240
FIRST_SEED = 50_000


def level(x):
    return np.sqrt((x ** 2).mean()) + 1e-9


def sounds(rng, toned, t):
    """name -> (one hit, how loud)"""
    hertz = np.fft.rfftfreq(len(t), 1 / SR)

    def noise(low, high):
        white = np.fft.rfft(rng.normal(0, 1, len(t)))
        return np.fft.irfft(white * np.exp(-.5 * (np.log(np.maximum(hertz, 1) / np.sqrt(low * high)) / (.5 * np.log(high / low))) ** 2), len(t))

    def even(low, high):
        x = noise(low, high)
        return x / level(x)

    def fades(rate):
        return np.exp(-t * rate)

    def tone(turns):
        return np.sin(2 * np.pi * turns)

    if toned:
        pitch, fall = rng.uniform(38, 65), rng.uniform(20, 160)
        kick = tone(pitch * t - fall / 30 * fades(30)) * fades(rng.uniform(5, 18)) + .1 * noise(1500, 5000) * fades(200)
        snare = rng.uniform(.4, 1) * even(900, 6000) * fades(rng.uniform(12, 28))
        snare = snare + rng.uniform(.2, 1) * tone(rng.uniform(150, 260) * t) * fades(rng.uniform(15, 30))
        tom = tone(rng.uniform(80, 180) * t + 2 * (1 - fades(20))) * fades(rng.uniform(6, 14))
    else:
        kick = even(35, 110) * fades(rng.uniform(10, 20))
        snare = even(300, 6000) * fades(rng.uniform(12, 28))
        tom = even(80, 300) * fades(14)
    hat, ride = even(5000, 10500) * fades(rng.uniform(25, 90)), even(2500, 9500) * fades(rng.uniform(3, 9))
    return dict(kick=(kick, rng.uniform(.7, 1.3)), snare=(snare, rng.uniform(.5, 1.1)), tom=(tom, .7), hat=(hat, rng.uniform(.1, .5)),
                ride=(ride, rng.uniform(.05, .3)))


def track(seconds, seed, toned):
    """One pattern of sixteen steps, played over and over with a fill every four bars"""
    rng = np.random.default_rng(seed)
    out, step = np.zeros(int(seconds * SR), np.float32), 60 / rng.uniform(75, 170) / 4
    kit = sounds(rng, toned, np.arange(int(.6 * SR)) / SR)
    bar = [[] for _ in range(16)]
    for i in range(0, 16, 4) if rng.random() < .5 else sorted({0, 8, *rng.integers(0, 16, 2).tolist()}):
        bar[i].append("kick")
    for i in (4, 12):
        bar[i].append("snare")
    for i in range(0, 16, int(rng.choice([1, 2, 4]))):
        bar[i].append("hat" if rng.random() < .8 else "ride")
    for i in range(int(seconds / step) - 4):
        hits = list(bar[i % 16])
        if i % 64 >= 60 and rng.random() < .6:
            hits.append("tom")
        if i % 64 == 0 and "ride" not in hits:
            hits.append("ride")
        for name in hits:
            hit, loud = kit[name]
            at = max(int((i * step + rng.normal(0, .004)) * SR), 0)
            part = hit[:max(0, len(out) - at)]
            out[at:at + len(part)] += (part * loud * rng.uniform(.8, 1.1)).astype(np.float32)
    return out / level(out)


@torch.inference_mode()
def main():
    front, bank = Front(), []
    for i in range(TRACKS):
        x = torch.from_numpy(track(SECONDS, FIRST_SEED + i, toned=i % 2 == 1) * .1)
        bank.append(quantise(front(x[None]))[0].T.numpy()[:FRAMES])
    np.save(FEATURES / "drums.npy", np.stack(bank))


if __name__ == "__main__":
    main()

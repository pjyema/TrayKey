# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""Music from a loudspeaker, through a room, into a microphone, worked out on stored spectrograms: training hears some windows this way.

The loudspeaker and the microphone cut the bass. The room adds the sum of its reflections to each partial. That sum is a random wave: its power is
the reverberant share of this frame and, decaying, of the frames before. Its phase does not follow the direct sound's, so it lifts one bin and
cancels the next. That jagged response, more than the echo's tail, is what costs keys; it stays the same for as long as a note holds and is another
one when the notes change. The room's own noise is one more random wave.

The ranges are those of simulated furnished rooms (T60 0.2 to 0.8 s, 0.4 to 3.5 m away) and three kinds of loudspeaker, with noise 5 to 25 dB under
the music. Rooms that were really measured then judged it (docs/research/key.md).
"""
from dataclasses import dataclass

import torch
import torch.nn.functional as F

from frontend import DB_FLOOR, DB_SCALE, HOP, SR

LONG_FILTERS_TO = 4.33              # octaves above A0: PitchNet's long frames below, its short ones above


@dataclass(frozen=True)
class Kind:
    """What the rooms need to know of a spectrogram. The tuples have a value an octave from A0."""
    per_octave: int
    hop: float                      # seconds
    doublings: int                  # 2 to this many frames of the echo's tail are summed
    coherent: tuple                 # how much of a bin is one partial, so that waves can cancel in it
    still: tuple                    # how much of the reflections stays the same through the window
    ripple: tuple                   # dB of the nearest reflections' jagged line
    noise_lift: float               # dB more noise in the short frames
    noise_width: float


OWN = Kind(per_octave=36, hop=HOP / SR, doublings=2, coherent=(.8, .85, .75, .6, .45, .35, .25, .15), still=(.75, .75, .8, .85, .75, .7, .7, .8),
           ripple=(3.9, 4.6, 4., 3.3, 2.8, 2.2, 2., 1.7), noise_lift=6., noise_width=1.6)
FINE = Kind(per_octave=12, hop=512 / SR, doublings=6, coherent=(1.,) * 8, still=(.8, .55, .35, .25, .2, .15, .12, .08),
            ripple=(2.6, 2.6, 2.2, 1.7, 1.6, 1.2, .9, .4), noise_lift=0., noise_width=3.)
FINE_HOLDS = (1., .9, .6, .3, .1, 0., 0., 0.)       # the low bins' long windows change slowly from frame to frame


def uniform(n, low, high, device):
    return low + (high - low) * torch.rand(n, 1, 1, device=device)


def by_octave(values, bins, per_octave, device):
    """A value an octave, put on every bin by straight lines."""
    at = ((torch.arange(bins, device=device) + .5) / per_octave - .5).clamp(0, len(values) - 1)
    i = at.long().clamp_max(len(values) - 2)
    values = torch.tensor(values, device=device)
    return values[i] + (at - i) * (values[i + 1] - values[i])


def smooth(z, kernel, dim):
    """White noise [B, T, F] made to change slowly along time (1) or frequency (2), as strong as it was."""
    kernel = torch.tensor(kernel, device=z.device)
    kernel = kernel / (kernel ** 2).sum().sqrt()
    batch, frames, bins = z.shape
    before = len(kernel) // 2
    z = z.reshape(-1, 1, bins) if dim == 2 else z.transpose(1, 2).reshape(-1, 1, frames)
    z = F.conv1d(F.pad(z, (before, len(kernel) - 1 - before), mode="circular"), kernel[None, None])
    return z.reshape(batch, frames, bins) if dim == 2 else z.reshape(batch, bins, frames).transpose(1, 2)


def heard(p, kind):
    """Power [B, T, F] -> the power the microphone gives."""
    n, frames, bins = p.shape
    device, per = p.device, kind.per_octave
    f = torch.arange(bins, device=device)[None, None] / per                     # octaves above A0
    own = kind is OWN

    # The loudspeaker's bass, 12 to 24 dB an octave from 45 to 540 Hz (half of them under 115); the microphone's, 6 dB from 40 to 145 Hz.
    corner, order = .7 + 3.6 * torch.rand(n, 1, 1, device=device) ** 1.4, uniform(n, 1, 2, device).round() * 2
    microphone = uniform(n, .5, 2.4, device)
    p = p / ((1 + 2 ** (2 * order * (corner - f))) * (1 + 4 ** (microphone - f))) * 10 ** (-uniform(n, 0, .15, device) * (f - 5).clamp_min(0))

    # The nearest reflections and the devices' own ripple: a jagged line, a semitone wide.
    if per > 12:
        line = F.interpolate(torch.randn(n, 1, -(-bins * 12 // per), device=device), bins, mode="linear", align_corners=True)
    else:
        line = smooth(torch.randn(n, 1, bins, device=device), (.5, 1., .5), 2)
    p = p * 10 ** (line * by_octave(kind.ripple, bins, per, device) * uniform(n, .05, .15, device))

    # The echo: 0.2 to 0.8 s, up to 1.8 times that in the bass. What comes before the window is taken as the music of its first frame.
    t60 = torch.exp(uniform(n, -1.6, -.22, device)) * (1 + uniform(n, 0, .8, device) * ((4 - f) / 3).clamp(0, 1))
    reverberant = torch.sigmoid(-(torch.randn(n, 1, 1, device=device) * 5 + 1) * .23)               # direct to reverberant: 1 +- 5 dB
    rate = 13.8 / t60
    keep, late = torch.exp(-rate * kind.hop), late_share(rate, kind.hop, f, own)
    q = torch.cat([p[:, :1], p[:, :-1]], 1)
    for i in range(kind.doublings):                                             # q + keep q[-1] + keep^2 q[-2] ...
        j = 2 ** i
        q = q + keep ** j * torch.cat([q[:, :1].expand(-1, min(j, frames), -1), q[:, :-j]], 1)[:, :frames]
    direct, wave = p * (1 - reverberant), reverberant * (p * (1 - late) + late * (1 - keep) * q)

    slope, ratio = uniform(n, 2, 7, device), uniform(n, 5, 25, device)          # dB an octave, dB under the music
    lift = kind.noise_lift * (f > LONG_FILTERS_TO)
    now = p.mean((1, 2), keepdim=True).clamp_min(1e-12)
    level = -ratio + kind.noise_width - .7 * slope + torch.randn(n, 1, 1, device=device) * 2 - slope * (f - 3.5).clamp_min(-3) + lift
    noise = now * 10 ** (level / 10)

    # The waves' sum in each bin: the direct sound is its real part, the reflections and the noise turn as they like.
    coherent, still = by_octave(kind.coherent, bins, per, device), by_octave(kind.still, bins, per, device)
    a, b = (coherent * still * wave).sqrt(), (coherent * ((1 - still) * wave + noise)).sqrt()
    fixed = [smooth(torch.randn(n, 1, bins, device=device) * .7071, (.4, 1., 1., .4) if own else (.4, 1., .4), 2) for _ in range(2)]
    moving = [torch.randn(n, frames, bins, device=device) * .7071 for _ in range(2)]
    if not own:
        holds = by_octave(FINE_HOLDS, bins, per, device)
        moving = [holds.sqrt() * smooth(z, (.3, .7, 1., 1., 1., .7, .3), 1) + (1 - holds).sqrt() * z for z in moving]
    real, imaginary = direct.sqrt() + a * fixed[0] + b * moving[0], a * fixed[1] + b * moving[1]
    return real ** 2 + imaginary ** 2 + (1 - coherent) * (wave + noise)


def late_share(rate, hop, f, own):
    """The share of the reverberant energy that comes a frame late or later. PitchNet's low bins look 1.3 hops wide, its high ones less."""
    if not own:
        return torch.exp(-rate * hop / 2)
    x = rate * hop
    return torch.where(f < LONG_FILTERS_TO, ((1 - torch.exp(-x)) / x * 1.3).clamp_max(.8), torch.exp(-.13 * rate))


def own_room(x, chance):
    """PitchNet's stored frames [B, T, 288] -> the same, a share `chance` of the windows as heard in a room, as loud as they were."""
    on = torch.rand(len(x), device=x.device) < chance
    y = x.float()
    if not on.any():
        return y
    p = 10 ** ((y[on] / DB_SCALE - DB_FLOOR) / 10)
    db = 10 * torch.log10(heard(p, OWN) + 1e-10)
    db = db + 10 * torch.log10(p.amax((1, 2), keepdim=True)) - db.amax((1, 2), keepdim=True)
    y = y.clone()
    y[on] = ((db + DB_FLOOR) * DB_SCALE).clamp(0, 255)
    return y


def fine_room(q, peak, chance):
    """FineNet's stored frames [B, T, 99] (dB = value / 2 - 90) and frame peaks [B, T] -> both as heard in a room.

    fine_input measures the bins against the waveform's peak. That follows the power over all frequencies, a bin counting by its width, so it moves
    by a rule of its own: here it stays what it was and the bins move against it."""
    on = torch.rand(len(q), device=q.device) < chance
    y, peak = q.float(), peak.clone()
    if not on.any():
        return y, peak
    p = 10 ** (y[on] / 20 - 9)
    width = 2 ** (torch.arange(q.shape[2], device=q.device) / 12)
    h = heard(p, FINE)

    def loudest(power):
        return (power * width).sum(2).topk(max(1, q.shape[1] // 50), 1)[0].mean(1).clamp_min(1e-12)

    louder = 10 * torch.log10(loudest(h) / loudest(p)) + 2. + 2 * torch.randn(len(p), device=q.device)
    y = y.clone()
    y[on] = ((10 * torch.log10(h + 1e-12) - louder[:, None, None] + 90) * 2).clamp(0, 255)
    return y, peak

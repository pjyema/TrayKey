# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-FileCopyrightText: 2024 Fraunhofer IIS (groupmm/real_time_plp, realtimeplp.py)
# SPDX-License-Identifier: GPL-3.0-or-later AND MIT
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
The real-time predominant local pulse (Meier, Chiu and Müller, TISMIR 2024) for the beat screen.

The algorithm is `groupmm/real_time_plp`'s `realtimeplp.py` (MIT, Fraunhofer IIS; pinned in this folder's README), written the way a screen over thousands of tracks needs it:
the same arithmetic frame for frame, but the complex exponentials of its tempogram, which that code recomputes for every tempo at every frame, are made once (in its own order of
operations, so the numbers are bit for bit its) and applied to all the tempi together. `check_plp.py` runs both on the same activations and compares them. What is given to it one frame at a time is the activation (a novelty value, whatever made it);
what it says back is whether this frame is a beat, how sure the recent kernels are (stability), and the tempo it picked.

At each frame: a tempogram over the last N_time seconds (the future half zero) picks the strongest tempo of its range and that tempo's phase; a windowed cosine at that tempo and
phase is added into a pulse buffer that is rolled one frame; a beat is where the buffer peaks at its cursor (half the window, plus the look-ahead); the stability of a beat is the
buffer's value there against the largest it has had.

Development only.
"""
from __future__ import annotations

from dataclasses import dataclass

import numpy as np
from scipy import signal


@dataclass(frozen=True)
class PulseFrame:
    """What one frame of the pulse says."""
    beat: bool
    stability: float        # 0 to 1, of the latest beat
    tempo: float            # BPM, of the kernel just added


class RealTimePlp:
    """One tracker: feed `process` one activation value per frame."""

    def __init__(self, framerate: float, theta: np.ndarray | None = None, n_time: float = 6.0, lookahead: int = 0, rule: str = "reference") -> None:
        self.framerate = framerate
        self.rule = rule
        self.theta = np.arange(60, 181, 1) if theta is None else np.asarray(theta)
        self.n = round(n_time * framerate)
        self.win = np.hanning(self.n)
        seconds = np.arange(self.n) / framerate
        omega = self.theta / 60.0
        # The reference's own expression, in its own order of operations, so that the numbers are bit for bit its: with a lone first value every tempo ties to 1e-17,
        # and only the same rounding breaks the tie the same way.
        self._exponentials = np.exp(-2 * np.pi * 1j * omega[:, None] * seconds[None, :])          # [tempi, n]
        self._positions = np.arange(self.n)
        self.lookahead = lookahead
        self.cursor = (self.n // 2) + lookahead
        self._half = self.n // 2
        self._tempo_buffer = np.zeros(self.n)
        self._pulse = np.zeros(self.n)
        self._last_distance = 1_000_000_000
        self._max_peak = -1.0
        self.stability = 0.0

    @property
    def pulse(self) -> np.ndarray:
        """The pulse buffer now (not normalised): the light's raw material."""
        return self._pulse

    def process(self, activation: float) -> PulseFrame:
        # The tempogram's buffer: only its left half rolls, so the future is zero.
        half = np.roll(self._tempo_buffer[:self._half], -1)
        half[-1] = activation
        self._tempo_buffer[:self._half] = half
        spectrum = np.sum(self._tempo_buffer * self.win * self._exponentials, axis=1)
        k = int(np.argmax(np.abs(spectrum)))
        tempo = float(self.theta[k])
        omega = (tempo / 60.0) / self.framerate
        phase = -np.angle(spectrum[k]) / (2 * np.pi)
        kernel = self.win * np.cos(2 * np.pi * ((self._positions * omega) - phase))

        self._pulse = np.roll(self._pulse, -1)
        self._pulse[-1] = 0.0
        self._pulse += kernel

        peaks, _ = signal.find_peaks(self._pulse, prominence=0.01)
        future = peaks[peaks > self.cursor]
        closest = int(future[0]) if len(future) else 0
        distance = closest - self.cursor
        if self.rule == "reference":
            beat = distance > self._last_distance          # the nearest peak ahead jumped: the one at the cursor has passed
        else:
            # "crossing": the same, but only when the peak that was next is within two frames of the cursor, so that a peak appearing where there was none (the reference's
            # rule counts it) is not a beat, only a peak that has arrived.
            beat = 0 < self._last_distance <= 2 and distance > self._last_distance
        self._last_distance = distance
        if beat:
            amplitude = float(self._pulse[self.cursor])
            self._max_peak = max(self._max_peak, amplitude)
            self.stability = amplitude / self._max_peak
        return PulseFrame(beat, self.stability, tempo)


def theta_around(tempo: float | None, share: float | None, low: int = 60, high: int = 180) -> np.ndarray:
    """The tempo grid: the full range, or `share` either side of a tempo (an oracle: the annotated one), never past 30-300 BPM."""
    if tempo is None or share is None:
        return np.arange(low, high + 1, 1)
    first = max(30, round(tempo * (1 - share)))
    last = min(300, round(tempo * (1 + share)))
    return np.arange(first, max(first + 1, last) + 1, 1)

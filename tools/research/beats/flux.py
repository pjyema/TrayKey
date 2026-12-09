# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

"""
The app's own onset flux, live, for the beat screen (its first two candidates).

`SpectralFluxTempoDetector.OnsetEnvelope` (TrayKey.TempoDetection) computes, for a window of audio: 1,024-sample Hann frames every 256 samples, 40 mel bands from 30 Hz to
11 kHz (triangular, over the FFT's bins), `log(1 + 10 * energy)` of each band, the rise (the sum of the bands' positive differences), and the rise minus its local mean over half a second.
A live follower cannot have two of those: the window's gain (it scales the window to a fixed RMS so that compression acts the same at any volume) and the mean are both taken over
audio that has not arrived. So here the gain is the running RMS of the last six seconds up to the frame's end, and the local average, as the real-time PLP's own, looks back only.
Everything else is the app's.

`bass_weight` multiplies the rise of the bands whose centre is under 150 Hz (a candidate of the beat screen: a kick moves the lowest bands, and the log compression lets a hi-hat count as much).

Development only.
"""
from __future__ import annotations

import numpy as np

FFT = 1024
HOP = 256
BANDS = 40
LOWEST_HZ = 30.0
HIGHEST_HZ = 11000.0
TARGET_RMS = 0.1
COMPRESSION = 10.0
GAIN_SECONDS = 6.0
LOCAL_AVERAGE_SECONDS = 0.107          # the real-time PLP's own: 10 frames at 93.75 a second


def mel_bands(sample_rate: int) -> list[tuple[int, np.ndarray, float]]:
    """The app's `BuildMelBands`: for each band, its first FFT bin, its weights, and its centre in Hz."""
    def to_mel(hz: float) -> float:
        return 2595.0 * np.log10(1 + hz / 700.0)

    def from_mel(mel: float) -> float:
        return 700.0 * (10 ** (mel / 2595.0) - 1)

    top = min(HIGHEST_HZ, sample_rate / 2.0)
    low_mel, high_mel = to_mel(LOWEST_HZ), to_mel(top)
    bin_hz = sample_rate / FFT
    edges = [from_mel(low_mel + (high_mel - low_mel) * i / (BANDS + 1)) for i in range(BANDS + 2)]
    result = []
    for b in range(BANDS):
        left, centre, right = edges[b], edges[b + 1], edges[b + 2]
        first = max(0, int(np.floor(left / bin_hz)))
        last = min(FFT // 2 - 1, max(first, int(np.ceil(right / bin_hz))))
        weights = np.zeros(last - first + 1, dtype=np.float32)
        for bin_ in range(first, last + 1):
            hz = bin_ * bin_hz
            weight = (hz - left) / max(centre - left, 1e-9) if hz <= centre else (right - hz) / max(right - centre, 1e-9)
            weights[bin_ - first] = max(0.0, weight)
        if not weights.any():
            weights[int(np.clip(round(centre / bin_hz) - first, 0, len(weights) - 1))] = 1.0
        result.append((first, weights, centre))
    return result


class AppFlux:
    """The flux of a whole recording, one value per frame, each using only what had arrived by the end of its frame."""

    def __init__(self, sample_rate: int = 22050, bass_weight: float = 1.0, bass_hz: float = 150.0) -> None:
        self.sample_rate = sample_rate
        self.frames_per_second = sample_rate / HOP
        self.window = np.hanning(FFT).astype(np.float32)
        bands = mel_bands(sample_rate)
        self.matrix = np.zeros((BANDS, FFT // 2 + 1), dtype=np.float32)
        for b, (first, weights, _) in enumerate(bands):
            self.matrix[b, first:first + len(weights)] = weights
        self.band_weight = np.array([bass_weight if centre < bass_hz else 1.0 for _, _, centre in bands], dtype=np.float64)
        self.average_frames = max(1, round(LOCAL_AVERAGE_SECONDS * self.frames_per_second))

    def activation(self, samples: np.ndarray) -> np.ndarray:
        x = np.asarray(samples, dtype=np.float32)
        count = (len(x) - FFT) // HOP + 1
        if count <= 0:
            return np.zeros(0)
        index = (np.arange(count) * HOP)[:, None] + np.arange(FFT)[None, :]
        frames = x[index] * self.window

        # The running RMS of the last six seconds, to the end of each frame, makes the gain.
        cumulative = np.concatenate([[0.0], np.cumsum(x.astype(np.float64) ** 2)])
        ends = np.arange(count) * HOP + FFT
        starts = np.maximum(0, ends - round(GAIN_SECONDS * self.sample_rate))
        rms = np.sqrt((cumulative[ends] - cumulative[starts]) / (ends - starts))
        gain = np.where(rms > 1e-6, TARGET_RMS / np.maximum(rms, 1e-6), 0.0).astype(np.float32)

        magnitudes = np.abs(np.fft.rfft(frames * gain[:, None], axis=1)).astype(np.float32)
        energy = magnitudes @ self.matrix.T                                       # [frames, bands]
        compressed = np.log1p(COMPRESSION * energy.astype(np.float64))
        rise = np.maximum(0.0, np.diff(compressed, axis=0, prepend=compressed[:1])) * self.band_weight
        flux = rise.sum(axis=1)
        flux[0] = 0.0

        # The real-time PLP's own normalisation: the novelty less its mean over the last frames (itself included), rectified.
        cumulative_flux = np.concatenate([[0.0], np.cumsum(flux)])
        low = np.maximum(0, np.arange(count) - self.average_frames + 1)
        mean = (cumulative_flux[np.arange(count) + 1] - cumulative_flux[low]) / self.average_frames
        return np.maximum(0.0, flux - mean)

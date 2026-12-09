// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>
/// Measures which notes are sounding in a block of mono audio, for the panel's notes view. Separate from <see cref="IKeyDetector"/>, which answers
/// "which key"; like it, the answer depends only on the audio given and it is not thread-safe.
/// </summary>
public interface IPitchProfiler
{
    int RequiredSampleRate { get; }

    int MinimumSampleCount { get; }

    /// <summary>The notes in <paramref name="monoSamples"/>, or false when there are none to hear (silence, noise, too little audio).</summary>
    bool TryProfile(ReadOnlySpan<float> monoSamples, out PitchProfile? profile);
}

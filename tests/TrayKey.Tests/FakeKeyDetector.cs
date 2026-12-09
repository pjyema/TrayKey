// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// A detector whose "audio" is a code: a constant sample value per key. It reports the keys present
/// in the window in proportion to how much of the window each occupies - a crude but honest model
/// of how a real detector responds to a window straddling two keys.
/// </summary>
/// <remarks>
/// This lets the listening pipeline (buffering, segmenting, smoothing, scheduling) be tested
/// exactly, with no model file and no audio device.
/// </remarks>
internal sealed class FakeKeyDetector(int sampleRate = 1000, double minimumSeconds = 3.0, string identity = "fake") : IKeyDetector
{
    public string Name => "fake";

    public string Identity => identity;

    public int RequiredSampleRate => sampleRate;

    public int MinimumSampleCount => (int)(sampleRate * minimumSeconds);

    public int Calls { get; private set; }

    /// <summary>Audio that the detector will read as <paramref name="key"/>.</summary>
    public float[] Encode(MusicalKey key, double seconds) =>
        [.. Enumerable.Repeat(0.1f + (key.Index * 0.01f), (int)(seconds * sampleRate))];

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        Calls++;
        scores = null;
        if (monoSamples.Length < MinimumSampleCount || SignalLevel.IsSilent(monoSamples))
        {
            return false;
        }

        var counts = new float[MusicalKey.Count];
        int coded = 0;
        foreach (float sample in monoSamples)
        {
            int index = (int)Math.Round((sample - 0.1f) / 0.01f);
            if (index is >= 0 and < MusicalKey.Count && sample > 0.05f)
            {
                counts[index]++;
                coded++;
            }
        }

        if (coded == 0)
        {
            return false;
        }

        // A little probability everywhere, as a softmax would give.
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = (0.9f * counts[i] / coded) + (0.1f / MusicalKey.Count);
        }

        scores = new KeyScores(counts);
        return true;
    }

    public void Dispose()
    {
    }
}

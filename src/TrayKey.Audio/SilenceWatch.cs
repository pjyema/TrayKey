// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>Notices a microphone that delivers nothing but exact zeros: muted in hardware, or blocked by Windows without an error. A working
/// microphone always delivers its own noise, so a run of exact zeros as long as <see cref="After"/> means it is not working. Counts
/// consecutive zero samples (a packet Windows flags as silent counts as zeros whatever it holds) and is silent once they reach the time given;
/// any other sample clears it. Pure and not thread-safe: one per session. The PC's sound has no such watch: silence there is normal.</summary>
public sealed class SilenceWatch(int sampleRate, TimeSpan? after = null)
{
    private readonly long needed = (long)Math.Ceiling(sampleRate * (after ?? DefaultAfter).TotalSeconds);
    private long zeros;

    /// <summary>The run of zeros that makes a microphone silent: three seconds.</summary>
    public static TimeSpan DefaultAfter { get; } = TimeSpan.FromSeconds(3);

    public TimeSpan After => after ?? DefaultAfter;

    /// <summary>Whether the last <see cref="After"/> of what it was given was exact zeros.</summary>
    public bool IsSilent => zeros >= needed;

    /// <summary>Takes a block of samples. Returns whether <see cref="IsSilent"/> changed.</summary>
    public bool Add(ReadOnlySpan<float> samples)
    {
        bool before = IsSilent;
        foreach (float sample in samples)
        {
            if (sample != 0f)
            {
                zeros = 0;
            }
            else if (zeros < needed)
            {
                zeros++;
            }
        }

        return IsSilent != before;
    }

    /// <summary>Takes <paramref name="count"/> samples that were flagged silent, whatever the packet holds. Returns whether
    /// <see cref="IsSilent"/> changed.</summary>
    public bool AddSilent(int count)
    {
        bool before = IsSilent;
        zeros = Math.Min(needed, zeros + count);
        return IsSilent != before;
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// The tempo's onsets, heard as they come: the same frames (1,024 samples every 256) and 40 mel bands as
/// <see cref="SpectralFluxTempoDetector"/>, one value for each frame that a sample completes, with only the past to take the gain and the
/// local average from. No window of audio is read twice and nothing is recomputed.
/// </summary>
public class LiveOnsetsTests
{
    private const int Rate = 22050;

    private static List<OnsetFrame> Run(LiveOnsets stream, ReadOnlySpan<float> audio, int piece = int.MaxValue)
    {
        var frames = new List<OnsetFrame>();
        for (int i = 0; i < audio.Length; i += piece)
        {
            stream.Add(audio.Slice(i, Math.Min(piece, audio.Length - i)), frames.Add);
        }

        return frames;
    }

    [Fact]
    public void AFrame_IsMadeForEveryHopOnceTheFirstWindowIsHeard()
    {
        var stream = new LiveOnsets(Rate);
        float[] audio = DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 5);

        List<OnsetFrame> frames = Run(stream, audio);

        Assert.Equal(((audio.Length - 1024) / 256) + 1, frames.Count);
        Assert.Equal(Enumerable.Range(0, frames.Count).Select(i => (long)i), frames.Select(frame => frame.Index));
        Assert.Equal(Rate / 256.0, stream.FramesPerSecond, precision: 9);
    }

    [Fact]
    public void WhatIsGivenInPieces_IsWhatIsGivenWhole()
    {
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 128, Rate, 8);

        List<OnsetFrame> whole = Run(new LiveOnsets(Rate), audio);
        List<OnsetFrame> pieces = Run(new LiveOnsets(Rate), audio, piece: 700);
        List<OnsetFrame> odd = Run(new LiveOnsets(Rate), audio, piece: 97);

        Assert.Equal(whole.Count, pieces.Count);
        Assert.Equal(whole.Count, odd.Count);
        for (int i = 0; i < whole.Count; i++)
        {
            Assert.Equal(whole[i].Onset, pieces[i].Onset, precision: 9);
            Assert.Equal(whole[i].Flux, odd[i].Flux, precision: 9);
        }
    }

    [Fact]
    public void AKick_MakesAnOnset_AtTheFrameThatHoldsIt_AndSilenceMakesNone()
    {
        var stream = new LiveOnsets(Rate);
        float[] audio = new float[Rate * 4];
        DrumFixtures.Render(DrumFixtures.Metronome, 60, Rate, 4).CopyTo(audio, 0);          // one click a second, from 0 s
        // Silence then one click at 3.0 s: nothing before it, and the onset lands where it is.
        Array.Clear(audio, 0, Rate * 2);
        List<OnsetFrame> frames = Run(stream, audio);

        OnsetFrame loudest = frames.MaxBy(frame => frame.Onset);
        long clickSample = 3L * Rate;
        Assert.InRange(clickSample - (loudest.Index * 256), 0, 1024);                     // the click is inside the loudest frame's window
        Assert.True(loudest.Onset > 1.0, $"a click is an onset: {loudest.Onset}");
        Assert.All(frames.Where(frame => frame.Index * 256 + 1024 < Rate * 2), frame => Assert.Equal(0.0, frame.Onset));
    }

    [Fact]
    public void TheSameMusicAtAnotherVolume_GivesTheSameOnsets_OnceTheGainHasSettled()
    {
        float[] audio = DrumFixtures.Render(DrumFixtures.FourOnTheFloor, 128, Rate, 20);
        List<OnsetFrame> loud = Run(new LiveOnsets(Rate), audio);
        List<OnsetFrame> quiet = Run(new LiveOnsets(Rate), [.. audio.Select(v => v * 0.1f)]);

        // The gain is the running RMS of the last six seconds, so after them the two see the same numbers.
        int settled = (int)(8 * Rate / 256.0);
        for (int i = settled; i < loud.Count; i++)
        {
            Assert.InRange(quiet[i].Flux, loud[i].Flux - 1e-4, loud[i].Flux + 1e-4);
        }
    }

    [Fact]
    public void AResetStartsOver_AndTheFramesAreNumberedFromTheStart()
    {
        var stream = new LiveOnsets(Rate);
        float[] audio = DrumFixtures.Render(DrumFixtures.Metronome, 120, Rate, 3);
        Run(stream, audio);

        stream.Reset();
        List<OnsetFrame> again = Run(stream, audio);

        Assert.Equal(0, again[0].Index);
        Assert.Equal(Run(new LiveOnsets(Rate), audio).Select(frame => frame.Onset), again.Select(frame => frame.Onset));
    }

    [Fact]
    public void TheOnset_IsTheFluxLessItsRecentMean_NeverNegative()
    {
        List<OnsetFrame> frames = Run(new LiveOnsets(Rate), DrumFixtures.Render(DrumFixtures.BoomBap, 90, Rate, 10));

        Assert.All(frames, frame => Assert.True(frame.Onset >= 0 && frame.Onset <= frame.Flux + 1e-12));
        Assert.Contains(frames, frame => frame.Onset > 0.5);
    }
}

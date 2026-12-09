// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The model read the way madmom reads a whole file:.</summary>
public class ChordOfflineTests
{
    private const int K = ChordClasses.Count;
    private const int Rate = 22050;

    private static readonly ChordCrf Flat = new(new double[K], new double[K, K], new double[K]);

    private static float[] Music(params (int Class, double Seconds)[] parts) =>
        [.. parts.SelectMany(part => Enumerable.Repeat(FakeChordDetector.Level(part.Class), (int)Math.Round(part.Seconds * Rate)))];

    [Fact]
    public void TheScores_AreOneForEveryFrameCentredOnEveryHop_ForAsManyFramesAsMadmomMakes()
    {
        float[] audio = Music((3, 1.0), (5, 1.0));          // 44,100 samples: 20 frames

        float[] scores = ChordOffline.Scores(new FakeChordDetector(), audio, TestContext.Current.CancellationToken);

        Assert.Equal(20 * K, scores.Length);
        int[] chosen = [.. Enumerable.Range(0, 20).Select(frame => Array.IndexOf(scores[(frame * K)..((frame + 1) * K)], 10f))];
        Assert.Equal([.. Enumerable.Repeat(3, 10), .. Enumerable.Repeat(5, 10)], chosen);
        Assert.Empty(ChordOffline.Scores(new FakeChordDetector(), [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AWholeFileWindow_IsCompleteOnBothSides_WithZeroFramesBeyondTheEnds()
    {
        var detector = new FakeChordDetector();

        ChordOffline.Scores(detector, Music((4, 1.0)), TestContext.Current.CancellationToken);

        float[] first = detector.Windows[0];
        float[] last = detector.Windows[^1];
        Assert.All(Enumerable.Range(0, 11), position => Assert.Equal(0f, first[position * 113]));
        Assert.All(Enumerable.Range(11, 10), position => Assert.NotEqual(0f, first[position * 113]));        // frames 0 to 9 exist; 10 frames
        Assert.All(Enumerable.Range(12, 11), position => Assert.Equal(0f, last[position * 113]));    // after the last frame: zeros, as madmom pads
    }

    [Fact]
    public void TheDecode_IsTheViterbiPathWithTheFinalPotentialAdded_WhichASingleBlipDoesNotSurvive()
    {
        // Transitions that favour staying put: the offline path keeps one chord through a single frame that says otherwise.
        var stay = new double[K, K];
        for (int y = 0; y < K; y++)
        {
            stay[y, y] = 5.0;
        }

        var crf = new ChordCrf(new double[K], stay, new double[K]);
        float[] scores = new float[10 * K];
        for (int t = 0; t < 10; t++)
        {
            scores[(t * K) + (t == 4 ? 9 : 2)] = 3f;
        }

        int[] path = ChordOffline.Decode(crf, scores);

        Assert.All(path, chord => Assert.Equal(2, chord));
    }

    [Fact]
    public void TheFinalPotential_DecidesTheLastFrame_AsMadmomsDoes()
    {
        var final = new double[K];
        final[7] = 100.0;
        var crf = new ChordCrf(new double[K], new double[K, K], final);
        float[] scores = new float[3 * K];
        for (int t = 0; t < 3; t++)
        {
            scores[(t * K) + 1] = 1f;
        }

        Assert.Equal([1, 1, 7], ChordOffline.Decode(crf, scores));
    }

    [Fact]
    public void WholeFrames_AreRequired_OfTheScoresTheDecoderIsGiven() =>
        Assert.Throws<ArgumentException>(() => ChordOffline.Decode(Flat, new float[K + 1]));

    [Fact]
    public void ThePosteriors_OfEveryFrame_SumToOne_HoweverLongTheFileAndLargeTheScores()
    {
        var random = new Random(7);
        var transitions = new double[K, K];
        for (int from = 0; from < K; from++)
        {
            for (int to = 0; to < K; to++)
            {
                transitions[from, to] = (random.NextDouble() * 8) - 4;
            }
        }

        double[] Potentials() => [.. Enumerable.Range(0, K).Select(_ => (random.NextDouble() * 6) - 3)];
        var crf = new ChordCrf(Potentials(), transitions, Potentials());
        float[] scores = [.. Enumerable.Range(0, 3000 * K).Select(_ => (float)((random.NextDouble() * 60) - 30))];

        float[] posteriors = ChordOffline.Posteriors(crf, scores);

        Assert.Equal(scores.Length, posteriors.Length);
        Assert.All(posteriors, probability => Assert.InRange(probability, 0f, 1f));
        for (int frame = 0; frame < 3000; frame++)
        {
            Assert.Equal(1.0, posteriors.AsSpan(frame * K, K).ToArray().Sum(probability => (double)probability), precision: 5);
        }
    }

    [Fact]
    public void OnScoresThatLeaveNoDoubt_TheDecodedClassIsAlmostCertain()
    {
        float[] scores = ChordOffline.Scores(new FakeChordDetector(), Music((3, 1.0), (5, 1.0)), TestContext.Current.CancellationToken);

        int[] path = ChordOffline.Decode(Flat, scores);
        float[] posteriors = ChordOffline.Posteriors(Flat, scores);

        Assert.All(Enumerable.Range(0, path.Length), frame => Assert.True(posteriors[(frame * K) + path[frame]] > 0.99f));
    }

    [Fact]
    public void ATwoClassChain_HasTheProbabilitiesWorkedOutByHand()
    {
        // Two frames and two classes that can happen (the other 23 are given no weight). As weights, not logarithms: the start is 2 and 1; a
        // step to the same class weighs 2 and to the other 1 (the start steps into the first frame, as the decoding has it); the first frame
        // scores 3 and 1, the second 1 and 2; the end is 1 and 3. The start reaches the first frame as 2*2 + 1*1 = 5 and 2*1 + 1*2 = 4, so the
        // four paths weigh 00: 5*3*2*1*1 = 30, 01: 5*3*1*2*3 = 90, 10: 4*1*1*1*1 = 4, 11: 4*1*2*2*3 = 48, 172 in all.
        const double Never = -1000;
        double[] start = [.. Enumerable.Repeat(Never, K)];
        start[0] = Math.Log(2);
        start[1] = 0;
        var transitions = new double[K, K];
        transitions[0, 0] = Math.Log(2);
        transitions[1, 1] = Math.Log(2);
        var final = new double[K];
        final[1] = Math.Log(3);
        float[] scores = [.. Enumerable.Repeat((float)Never, 2 * K)];
        scores[0] = MathF.Log(3);
        scores[1] = 0;
        scores[K] = 0;
        scores[K + 1] = MathF.Log(2);

        float[] posteriors = ChordOffline.Posteriors(new ChordCrf(start, transitions, final), scores);

        Assert.Equal(120.0 / 172, posteriors[0], precision: 5);
        Assert.Equal(52.0 / 172, posteriors[1], precision: 5);
        Assert.Equal(34.0 / 172, posteriors[K], precision: 5);
        Assert.Equal(138.0 / 172, posteriors[K + 1], precision: 5);
        Assert.All(Enumerable.Range(2, K - 2), other => Assert.Equal(0f, posteriors[other]));
    }

    [Fact]
    public void TheFinalPotential_MakesTheLastFrameSure_AsItDecidesItInTheDecode()
    {
        var final = new double[K];
        final[7] = 100.0;
        var crf = new ChordCrf(new double[K], new double[K, K], final);
        float[] scores = new float[3 * K];
        for (int t = 0; t < 3; t++)
        {
            scores[(t * K) + 1] = 1f;
        }

        float[] posteriors = ChordOffline.Posteriors(crf, scores);

        Assert.True(posteriors[(2 * K) + 7] > 0.999f);
        Assert.True(posteriors[(1 * K) + 7] < 0.1f);
    }

    [Fact]
    public void ThePosteriors_NeedWholeFrames_AndNoFramesGiveNone()
    {
        Assert.Throws<ArgumentException>(() => ChordOffline.Posteriors(Flat, new float[K + 1]));
        Assert.Empty(ChordOffline.Posteriors(Flat, []));
    }
}

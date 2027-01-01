// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A chord model over a whole file: every frame scored once, from a window with music on both sides, and the CRF's path through them.</summary>
public class ChordOfflineTests
{
    private const int K = ChordClasses.Count;
    private const int Rate = 22050;

    private static readonly ChordCrf Flat = new(new double[K], new double[K, K], new double[K]);

    private static float[] Music(params (int Class, double Seconds)[] parts) =>
        [.. parts.SelectMany(part => Enumerable.Repeat(FakeChordDetector.Level(part.Class), (int)Math.Round(part.Seconds * Rate)))];

    private static int[] Chosen(float[] scores) =>
        [.. Enumerable.Range(0, scores.Length / K).Select(frame => Array.IndexOf(scores[(frame * K)..((frame + 1) * K)], 10f))];

    [Fact]
    public void TheScores_AreOneForEveryFrameCentredOnEveryHop_HoweverManyWindowsTheFileTakes()
    {
        var detector = new FakeChordDetector();

        ChordFrames found = ChordOffline.Scores(detector, Music((3, 7.0), (5, 8.0), (1, 2.5)), TestContext.Current.CancellationToken);

        Assert.Equal([.. Enumerable.Repeat(3, 70), .. Enumerable.Repeat(5, 80), .. Enumerable.Repeat(1, 25)], Chosen(found.Chords));
        Assert.Empty(found.Keys);
        Assert.True(detector.Windows.Count > 2);
        Assert.Empty(ChordOffline.Scores(new FakeChordDetector(), [], TestContext.Current.CancellationToken).Chords);
    }

    [Fact]
    public void AFileShorterThanAWindow_HasSilenceBeforeItsStartAndAfterItsEnd_AndOnlyItsOwnFramesCount()
    {
        var detector = new FakeChordDetector();

        ChordFrames found = ChordOffline.Scores(detector, Music((4, 1.0)), TestContext.Current.CancellationToken);

        float[] window = Assert.Single(detector.Windows);
        int half = detector.FrameSamples / 2;
        Assert.Equal(((detector.WindowFrames - 1) * detector.HopSamples) + detector.FrameSamples, window.Length);
        Assert.All(window[..half], sample => Assert.Equal(0f, sample));
        Assert.All(window[half..(half + Rate)], sample => Assert.Equal(FakeChordDetector.Level(4), sample));
        Assert.All(window[(half + Rate)..], sample => Assert.Equal(0f, sample));
        Assert.Equal([.. Enumerable.Repeat(4, 10)], Chosen(found.Chords));
    }

    [Theory]
    [InlineData(6.0)]
    [InlineData(6.1)]
    [InlineData(11.0)]
    [InlineData(16.3)]
    public void OnlyTheFilesOwnEnds_ComeFromTheEdgeOfAWindow_AndNoWindowRunsPastTheFile(double seconds)
    {
        var detector = new DetectorThatNamesItsFrames();

        float[] chords = ChordOffline.Scores(detector, new float[(int)Math.Round(seconds * Rate)], TestContext.Current.CancellationToken).Chords;

        int frames = (int)Math.Round(seconds * 10);
        int[] place = [.. Enumerable.Range(0, frames).Select(frame => (int)chords[frame * K])];
        int edge = detector.EdgeFrames;
        Assert.Equal(Enumerable.Range(0, edge), place[..edge]);
        Assert.Equal(Enumerable.Range(detector.WindowFrames - edge, edge), place[^edge..]);
        Assert.All(place[edge..^edge], at => Assert.InRange(at, edge, detector.WindowFrames - edge - 1));
    }

    [Fact]
    public void AModelThatKnowsKeys_GivesThemForEveryFrameToo()
    {
        var key = KeyNotation.Parse("E minor");

        ChordFrames found = ChordOffline.Scores(new FakeChordDetector { Key = key }, Music((3, 15.0)), TestContext.Current.CancellationToken);

        Assert.Equal(150 * MusicalKey.Count, found.Keys.Length);
        Assert.All(Enumerable.Range(0, 150), frame => Assert.Equal(-0.01f, found.Keys[(frame * MusicalKey.Count) + key.Index]));
    }

    /// <summary>Scores the first class of each frame with the frame's place in its window.</summary>
    private sealed class DetectorThatNamesItsFrames : IChordDetector
    {
        public int SampleRate => Rate;

        public int FrameSamples => 4096;

        public int HopSamples => 2205;

        public int WindowFrames => 60;

        public int EdgeFrames => 5;

        public ChordFrames Score(ReadOnlySpan<float> audio)
        {
            var chords = new float[WindowFrames * K];
            for (int frame = 0; frame < WindowFrames; frame++)
            {
                chords[frame * K] = frame;
            }

            return new ChordFrames(chords, []);
        }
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
        float[] scores = ChordOffline.Scores(new FakeChordDetector(), Music((3, 1.0), (5, 1.0)), TestContext.Current.CancellationToken).Chords;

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

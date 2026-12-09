// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A whole-song analysis can be cancelled from inside the long loops, so they take a token and look at it about once a second of audio
/// (and not at all when none is given).</summary>
public class ReplayCancellationTests
{
    private const int Rate = 22050;

    private static CancellationToken Cancelled()
    {
        var source = new CancellationTokenSource();
        source.Cancel();
        return source.Token;
    }

    [Fact]
    public void TheAudioReplay_StopsWhenItsTokenIsCancelled()
    {
        var detector = new FakeKeyDetector(Rate);

        Assert.ThrowsAny<OperationCanceledException>(() => AudioReplay.Run(
            detector.Encode(KeyNotation.Parse("C major"), 60), Rate, detector, null, 15, cancellationToken: Cancelled()));
        Assert.Equal(0, detector.Calls);
    }

    [Fact]
    public void TheBeatReplay_StopsWhenItsTokenIsCancelled()
    {
        var follower = new FakeBeatFollower(Rate, 120);

        Assert.ThrowsAny<OperationCanceledException>(() => BeatReplay.Run(
            new float[60 * Rate], Rate, follower, null, cancellationToken: Cancelled()));
        Assert.True(follower.TotalFed < 2 * Rate);
    }

    [Fact]
    public void TheChordScores_StopWhenTheirTokenIsCancelled()
    {
        var detector = new FakeChordDetector();

        Assert.ThrowsAny<OperationCanceledException>(() => ChordOffline.Scores(detector, new float[600 * Rate], Cancelled()));
        Assert.Empty(detector.Windows);
    }

    [Fact]
    public void WithNoToken_TheReplaysRunAsTheyAlwaysDid()
    {
        var detector = new FakeKeyDetector(Rate);

        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            detector.Encode(KeyNotation.Parse("C major"), 30), Rate, detector, null, 15, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotEmpty(readings);
    }
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public class LocalKeyTimelineTests
{
    private static MusicalKey K(string text) => KeyNotation.Parse(text);

    private static SettledKeySpan Span(double at, double seconds, string key) =>
        new(at, seconds, new KeyEstimate(K(key), 0.8, 0.8, IsSettled: true, EvidenceSeconds: 15));

    private static LocalKeyTimeline Timeline(params string[] lines)
    {
        Assert.True(LocalKeyTimeline.TryParse(lines, out LocalKeyTimeline timeline));
        return timeline;
    }

    [Fact]
    public void TryParse_ReadsTheDatasetsFormsAndSkipsAHeader()
    {
        LocalKeyTimeline plain = Timeline("start;end;localkey", "0.0;10.5;F:maj", "10.5;20;C:maj");
        LocalKeyTimeline quoted = Timeline("start;end;key", "1.26;31.68;\"C:min\"", "31.68;40.56;\"D#:maj\"");

        Assert.Equal(2, plain.Segments.Count);
        Assert.Equal(new LocalKeySegment(0, 10.5, K("F major")), plain.Segments[0]);
        Assert.Equal(K("D# major"), quoted.Segments[1].Key);
    }

    [Theory]
    [InlineData("0;10;F:maj", "oops;20;C:maj")]      // a bad line after the first is an error, not a header
    [InlineData("10;5;F:maj", "")]                    // ends before it starts
    public void TryParse_RefusesWhatIsNotATimeline(string first, string second)
    {
        Assert.False(LocalKeyTimeline.TryParse([first, second], out _));
    }

    [Fact]
    public void ShareOfSettledTime_CountsOnlyTheTimeTheShownKeyIsTheKeyOfThatMoment()
    {
        // Ten seconds in F major, then ten in C major; the display shows F major throughout, so half the time is right.
        LocalKeyTimeline timeline = Timeline("0;10;F:maj", "10;20;C:maj");

        double share = timeline.ShareOfSettledTime([Span(0, 20, "F major")], (shown, local) => shown == local);

        Assert.Equal(0.5, share, 6);
    }

    [Fact]
    public void ShareOfSettledTime_FollowsAKeyThatChangesWithTheMusic()
    {
        LocalKeyTimeline timeline = Timeline("0;10;F:maj", "10;20;C:maj");

        double share = timeline.ShareOfSettledTime([Span(0, 10, "F major"), Span(10, 10, "C major")], (shown, local) => shown == local);

        Assert.Equal(1.0, share, 6);
    }

    [Fact]
    public void ShareOfSettledTime_CountsTimeBeyondTheReferenceAsAMissAndNoSpansAsZero()
    {
        LocalKeyTimeline timeline = Timeline("0;10;F:maj");

        Assert.Equal(0.5, timeline.ShareOfSettledTime([Span(0, 20, "F major")], (shown, local) => shown == local), 6);
        Assert.Equal(0, timeline.ShareOfSettledTime([], (shown, local) => shown == local));
    }

    [Fact]
    public void ShareOfSettledTime_TakesTheMatchRuleAsGiven()
    {
        LocalKeyTimeline timeline = Timeline("0;10;F:maj");

        // D minor is F major's relative: compatible, not the same.
        Assert.Equal(0, timeline.ShareOfSettledTime([Span(0, 10, "D minor")], (shown, local) => shown == local));
        Assert.Equal(1, timeline.ShareOfSettledTime([Span(0, 10, "D minor")], KeyComparison.IsHarmonicallyCompatible), 6);
    }
}

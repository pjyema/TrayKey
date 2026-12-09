// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// madmom's online DBN beat tracker: the forward algorithm over a state space of tempo and position in the beat, one frame of activation
/// at a time, held to
/// <c>DBNBeatTrackingProcessor(online=True)</c> on the fixture's activations (<c>tools/models/make-beat-fixtures.py</c>): the same beats,
/// at the full range and in a narrower one.
/// </summary>
public class BeatDbnTests
{
    private static readonly Lazy<JsonElement> Fixture = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "beat-dbn.json"))).RootElement);

    public static TheoryData<int> Cases()
    {
        var data = new TheoryData<int>();
        for (int i = 0; i < Fixture.Value.GetProperty("cases").GetArrayLength(); i++)
        {
            data.Add(i);
        }

        return data;
    }

    private static double[] Numbers(JsonElement list) => [.. list.EnumerateArray().Select(value => value.GetDouble())];

    private static List<double> Beats(BeatDbn dbn, double[] activation)
    {
        var beats = new List<double>();
        for (int frame = 0; frame < activation.Length; frame++)
        {
            if (dbn.Step((float)activation[frame]))
            {
                beats.Add(frame / 100.0);
            }
        }

        return beats;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheBeats_AreTheOnesMadmomIssues_FrameForFrame(int index)
    {
        JsonElement fixture = Fixture.Value.GetProperty("cases")[index];
        var dbn = new BeatDbn(fixture.GetProperty("low").GetDouble(), fixture.GetProperty("high").GetDouble());
        double[] activation = Numbers(fixture.GetProperty("activation"));
        double[] expected = Numbers(fixture.GetProperty("beats"));

        List<double> beats = Beats(dbn, activation);

        Assert.Equal(expected.Length, beats.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], beats[i], 1e-9);
        }
    }

    [Fact]
    public void TheTempo_IsThatOfTheLastTwoBeats()
    {
        JsonElement fixture = Fixture.Value.GetProperty("cases")[0];          // 120 BPM
        var dbn = new BeatDbn();
        double[] activation = Numbers(fixture.GetProperty("activation"));

        _ = Beats(dbn, activation);

        Assert.InRange(dbn.TempoBpm, 117, 123);
    }

    [Fact]
    public void AfterAReset_ItHasForgottenTheTempo_AndBeatsComeAsTheyDidTheFirstTime()
    {
        JsonElement fixture = Fixture.Value.GetProperty("cases")[1];
        double[] activation = Numbers(fixture.GetProperty("activation"));
        var dbn = new BeatDbn();
        List<double> first = Beats(dbn, activation);

        dbn.Reset();
        List<double> second = Beats(dbn, activation);

        Assert.Equal(first, second);
    }

    [Fact]
    public void NarrowingTheRangeWhileItRuns_KeepsItOnTheBeat_AndTheTempoInsideTheRange()
    {
        JsonElement fixture = Fixture.Value.GetProperty("cases")[0];          // 120 BPM
        double[] activation = Numbers(fixture.GetProperty("activation"));
        var dbn = new BeatDbn();
        var beats = new List<double>();
        for (int frame = 0; frame < activation.Length; frame++)
        {
            if (frame == 700)
            {
                dbn.SetRange(100, 140);
            }

            if (dbn.Step((float)activation[frame]))
            {
                beats.Add(frame / 100.0);
            }
        }

        double[] after = [.. beats.Where(time => time > 8.0)];
        Assert.True(after.Length >= 4);
        Assert.All(after.Zip(after.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 0.46, 0.54));
        Assert.InRange(dbn.TempoBpm, 100, 140);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    public void AnActivationThatRulesOutEveryState_StartsItOverWithoutNaNs_AndLetsTheNextBeatsThrough(float extreme)
    {
        var dbn = new BeatDbn();

        for (int frame = 0; frame < 400; frame++)
        {
            _ = dbn.Step(extreme);
        }

        // Then music: a beat a half second at 120 BPM, as the first fixture has it. It is found again, the first beat or two aside.
        double[] activation = Numbers(Fixture.Value.GetProperty("cases")[0].GetProperty("activation"));
        List<double> beats = Beats(dbn, activation);

        Assert.True(double.IsFinite(dbn.TempoBpm));
        Assert.True(beats.Count > 10, $"{beats.Count} beats");
        double[] late = [.. beats.Where(time => time > 8.0)];
        Assert.All(late.Zip(late.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 0.45, 0.55));
    }

    [Fact]
    public void ARangeThatIsNotARange_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BeatDbn(120, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BeatDbn().SetRange(0, 100));
    }
}

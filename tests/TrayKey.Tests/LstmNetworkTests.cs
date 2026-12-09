// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// The beat networks' LSTMs, run a frame at a time, held to madmom's own <c>LSTMLayer</c>, <c>FeedForwardLayer</c> and ensemble on small
/// random networks (<c>tools/models/make-beat-fixtures.py</c>): three layers with peepholes, a sigmoid output, and the average of two networks.
/// </summary>
public class LstmNetworkTests
{
    private static readonly Lazy<JsonElement> Fixture = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "beat-lstm.json"))).RootElement);

    private static float[][] Input()
    {
        int width = Fixture.Value.GetProperty("inputs").GetInt32();
        float[] all = [.. Fixture.Value.GetProperty("input").EnumerateArray().Select(value => (float)value.GetDouble())];
        return [.. Enumerable.Range(0, all.Length / width).Select(step => all.AsSpan(step * width, width).ToArray())];
    }

    private static double[] Expected(string name, int index = -1) =>
        [.. (index < 0 ? Fixture.Value.GetProperty(name) : Fixture.Value.GetProperty(name)[index])
            .EnumerateArray().Select(value => value.GetDouble())];

    private static LstmNetworkWeights[] Weights() => [.. Fixture.Value.GetProperty("networks").EnumerateArray().Select(BeatModel.ReadNetwork)];

    [Fact]
    public void EachNetwork_SaysWhatMadmomsSaid_FrameByFrame()
    {
        float[][] input = Input();
        LstmNetworkWeights[] weights = Weights();

        for (int n = 0; n < weights.Length; n++)
        {
            var network = new LstmNetwork(weights[n]);
            double[] expected = Expected("outputs", n);
            for (int step = 0; step < input.Length; step++)
            {
                Assert.Equal(expected[step], network.Step(input[step]), 2e-6);
            }
        }
    }

    [Fact]
    public void TheEnsemble_IsTheAverage_AndAResetStartsItOver()
    {
        float[][] input = Input();
        var ensemble = new BeatNetworks(Weights());
        double[] expected = Expected("average");

        double[] first = [.. input.Select(frame => (double)ensemble.Step(frame))];
        ensemble.Reset();
        double[] second = [.. input.Select(frame => (double)ensemble.Step(frame))];

        for (int step = 0; step < input.Length; step++)
        {
            Assert.Equal(expected[step], first[step], 2e-6);
        }

        Assert.Equal(first, second);
        Assert.Equal(2, ensemble.NetworkCount);
    }

    [Fact]
    public void AFrameOfTheWrongWidth_IsRefused()
    {
        var network = new LstmNetwork(Weights()[0]);

        Assert.Throws<ArgumentException>(() => network.Step(new float[Fixture.Value.GetProperty("inputs").GetInt32() + 1]));
    }
}

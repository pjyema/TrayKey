// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>madmom's ensemble of beat networks: the same features through each, the activations averaged.</summary>
public sealed class BeatNetworks
{
    private readonly LstmNetwork[] networks;

    public BeatNetworks(IEnumerable<LstmNetworkWeights> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        networks = [.. weights.Select(w => new LstmNetwork(w))];
        ArgumentOutOfRangeException.ThrowIfZero(networks.Length);
        if (networks.Any(network => network.Inputs != networks[0].Inputs))
        {
            throw new ArgumentException("The networks do not agree on their inputs.", nameof(weights));
        }
    }

    public int NetworkCount => networks.Length;

    public int Inputs => networks[0].Inputs;

    public void Reset()
    {
        foreach (LstmNetwork network in networks)
        {
            network.Reset();
        }
    }

    public float Step(ReadOnlySpan<float> features)
    {
        float sum = 0;
        foreach (LstmNetwork network in networks)
        {
            sum += network.Step(features);
        }

        return sum / networks.Length;
    }
}

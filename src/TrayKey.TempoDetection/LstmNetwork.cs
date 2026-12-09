// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2012-2014 Department of Computational Perception, Johannes Kepler University, Linz, Austria
// SPDX-FileCopyrightText: 2012-2014 Austrian Research Institute for Artificial Intelligence (OFAI), Vienna, Austria
// SPDX-License-Identifier: GPL-3.0-or-later AND BSD-2-Clause
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>One of madmom's beat networks, run a frame at a time: a beat activation, 0 to 1, for each frame of features, its state kept
/// between calls.</summary>
public sealed class LstmNetwork
{
    private readonly LstmLayer[] layers;
    private readonly float[] outputWeights;
    private readonly float outputBias;

    public LstmNetwork(LstmNetworkWeights weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentOutOfRangeException.ThrowIfZero(weights.Layers.Count);
        layers = [.. weights.Layers.Select(layer => new LstmLayer(layer))];
        for (int k = 1; k < layers.Length; k++)
        {
            if (weights.Layers[k].Inputs != weights.Layers[k - 1].Units)
            {
                throw new ArgumentException("A layer's inputs are not the one before's outputs.", nameof(weights));
            }
        }

        outputWeights = weights.OutputWeights;
        outputBias = weights.OutputBias;
        if (outputWeights.Length != weights.Layers[^1].Units)
        {
            throw new ArgumentException("The output weights do not fit the last layer.", nameof(weights));
        }
    }

    public int Inputs => layers[0].Inputs;

    public void Reset()
    {
        foreach (LstmLayer layer in layers)
        {
            layer.Reset();
        }
    }

    public float Step(ReadOnlySpan<float> features)
    {
        if (features.Length != Inputs)
        {
            throw new ArgumentException($"A frame has {Inputs} features, not {features.Length}.", nameof(features));
        }

        ReadOnlySpan<float> x = features;
        foreach (LstmLayer layer in layers)
        {
            layer.Step(x);
            x = layer.Output;
        }

        float sum = outputBias;
        for (int i = 0; i < outputWeights.Length; i++)
        {
            sum += x[i] * outputWeights[i];
        }

        return LstmLayer.Sigmoid(sum);
    }
}

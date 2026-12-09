// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Numerics;
using System.Runtime.InteropServices;

namespace TrayKey.TempoDetection;

/// <summary>One of madmom's LSTM layers, run a frame at a time: <c>i = sigmoid(x Wi + b + p * state + h Ri)</c>, the forget gate the same, <c>c =
/// tanh(x Wc + b + h Rc)</c>, <c>state = c i + state f</c>,
/// <c>o = sigmoid(x Wo + b + p * state + h Ro)</c> (with the new state), <c>h = tanh(state) o</c>. Each unit's row of weights is its
/// input's and its recurrence's together, so one dot product against <c>[x, h]</c> does both, padded to whole vectors.</summary>
internal sealed class LstmLayer
{
    private const int Gates = 4;

    private readonly int inputs;
    private readonly int units;
    private readonly int stride;
    private readonly float[] weights;
    private readonly float[] bias;
    private readonly float[] peephole;
    private readonly float[] joined;
    private readonly float[] pre;
    private readonly float[] state;
    private readonly float[] output;

    public LstmLayer(LstmLayerWeights layer)
    {
        inputs = layer.Inputs;
        units = layer.Units;
        int width = inputs + units;
        if (layer.Weights.Length != Gates * units * width || layer.Bias.Length != Gates * units || layer.Peephole.Length != Gates * units)
        {
            throw new ArgumentException("An LSTM layer's arrays do not fit its size.", nameof(layer));
        }

        stride = (width + Vector<float>.Count - 1) / Vector<float>.Count * Vector<float>.Count;
        weights = new float[Gates * units * stride];
        for (int row = 0; row < Gates * units; row++)
        {
            Array.Copy(layer.Weights, row * width, weights, row * stride, width);
        }

        bias = layer.Bias;
        peephole = layer.Peephole;
        joined = new float[stride];
        pre = new float[Gates * units];
        state = new float[units];
        output = new float[units];
    }

    public int Inputs => inputs;

    public ReadOnlySpan<float> Output => output;

    public void Reset()
    {
        Array.Clear(state);
        Array.Clear(output);
    }

    public void Step(ReadOnlySpan<float> input)
    {
        input.CopyTo(joined);
        output.CopyTo(joined.AsSpan(inputs));
        // Four rows at a time against the same inputs: four sums that do not wait on each other (a single sum is bound by the latency of
        // its adds), and each input read once for four.
        for (int row = 0; row < Gates * units; row += 4)
        {
            Dot4(row);
        }

        for (int row = 0; row < Gates * units; row++)
        {
            pre[row] += bias[row];
        }

        for (int h = 0; h < units; h++)
        {
            float inputGate = Sigmoid(pre[h] + (peephole[h] * state[h]));
            float forgetGate = Sigmoid(pre[units + h] + (peephole[units + h] * state[h]));
            float cell = MathF.Tanh(pre[(2 * units) + h]);
            state[h] = (cell * inputGate) + (state[h] * forgetGate);
            float outputGate = Sigmoid(pre[(3 * units) + h] + (peephole[(3 * units) + h] * state[h]));
            output[h] = MathF.Tanh(state[h]) * outputGate;
        }
    }

    internal static float Sigmoid(float x) => 0.5f + (0.5f * MathF.Tanh(0.5f * x));            // madmom's

    private void Dot4(int row)
    {
        ref float z = ref MemoryMarshal.GetArrayDataReference(joined);
        ref float w = ref MemoryMarshal.GetArrayDataReference(weights);
        nuint first = (nuint)(row * stride);
        nuint second = first + (nuint)stride;
        nuint third = second + (nuint)stride;
        nuint fourth = third + (nuint)stride;
        Vector<float> a = Vector<float>.Zero;
        Vector<float> b = Vector<float>.Zero;
        Vector<float> c = Vector<float>.Zero;
        Vector<float> d = Vector<float>.Zero;
        for (nuint i = 0; i < (nuint)stride; i += (nuint)Vector<float>.Count)
        {
            Vector<float> input = Vector.LoadUnsafe(ref z, i);
            a += Vector.LoadUnsafe(ref w, first + i) * input;
            b += Vector.LoadUnsafe(ref w, second + i) * input;
            c += Vector.LoadUnsafe(ref w, third + i) * input;
            d += Vector.LoadUnsafe(ref w, fourth + i) * input;
        }

        pre[row] = Vector.Sum(a);
        pre[row + 1] = Vector.Sum(b);
        pre[row + 2] = Vector.Sum(c);
        pre[row + 3] = Vector.Sum(d);
    }
}

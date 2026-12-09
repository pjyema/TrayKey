// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>One LSTM layer's weights as <c>madmom-beats.json</c> holds them: <c>Weights</c> are [gate][unit][the layer's input, then its own
/// previous output], the gates being the input, the forget, the cell and the output; <c>Bias</c> and <c>Peephole</c> are [gate][unit] (the
/// cell has no peephole).</summary>
public sealed record LstmLayerWeights(int Inputs, int Units, float[] Weights, float[] Bias, float[] Peephole);

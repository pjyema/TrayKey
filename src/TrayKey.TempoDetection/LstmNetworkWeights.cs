// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>One network: LSTM layers, then a sigmoid of the last layer's output against the output weights and a bias.</summary>
public sealed record LstmNetworkWeights(IReadOnlyList<LstmLayerWeights> Layers, float[] OutputWeights, float OutputBias);

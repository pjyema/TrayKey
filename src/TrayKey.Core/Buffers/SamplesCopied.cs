// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Buffers;

/// <summary>What <see cref="ListeningBuffer.CopySince"/> copied.</summary>
public readonly record struct SamplesCopied(int Count, long First, long Next, long Segment);

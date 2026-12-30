// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli;

/// <summary>Which key detector <c>--key-detector</c> forces, or <see cref="Auto"/> for the default.</summary>
internal enum KeyDetectorChoice
{
    /// <summary>What the tray runs: TrayKey's own networks; without their file S-KEY and madmom fused, or S-KEY alone; otherwise none.</summary>
    Auto,

    /// <summary>Force S-KEY alone; an error (not a silent fallback) if the model is missing.</summary>
    SKey,

    /// <summary>Force the model-less chroma-template detector, model or no model.</summary>
    Chroma,

    /// <summary>madmom's key network alone; an error if its files are missing.</summary>
    Madmom,

    /// <summary>S-KEY and madmom fused, weighted by <c>--fusion-weights</c>; an error if either is missing.</summary>
    Fused,
}

// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>One line of a manifest that is neither blank nor a comment: its number in the file (from 1), the line trimmed, and its fields, trimmed
/// and split at <c>|</c>, a tab or <c>;</c>.</summary>
public readonly record struct ManifestLine(int Number, string Text, IReadOnlyList<string> Fields);

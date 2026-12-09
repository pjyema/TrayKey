// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>One track of a reference manifest: the audio, and the file that annotates it (the beats of a beats file).</summary>
public sealed record ReferenceEntry(string AudioPath, string ReferencePath);

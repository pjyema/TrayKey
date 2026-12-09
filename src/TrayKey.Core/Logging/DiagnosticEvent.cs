// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Logging;

/// <summary>One thing worth remembering about what the app did, and when.</summary>
/// <param name="At">When it happened, on the machine's local clock.</param>
/// <param name="Category">What part of the app it came from, in a word: "capture", "segment", "analysis".</param>
/// <param name="Message">What happened, on one line.</param>
public sealed record DiagnosticEvent(DateTimeOffset At, string Category, string Message);

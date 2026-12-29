// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio.Tags;

/// <summary>The outcome of one write, and the tags the file has afterwards (<c>null</c> when it could not be read).</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Tags">The file's key and BPM tags now.</param>
/// <param name="Error">The kind and code of an error, for the log: never a message, which names the file.</param>
public sealed record TagWriteResult(TagWriteOutcome Outcome, TagValues? Tags = null, string? Error = null);

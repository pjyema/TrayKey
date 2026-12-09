// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>A sound device a person can choose to listen to. The ID is Windows' own and names the same device from one run to the next; the name is
/// what Windows shows for it, kept beside the ID so a device that is not plugged in can still be named.</summary>
public sealed record AudioDevice(string Id, string Name);

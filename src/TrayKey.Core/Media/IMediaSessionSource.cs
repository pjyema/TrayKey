// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Media;

/// <summary>Where the system's media-session information comes from - Windows' transport controls in the tray,
/// a fake in tests.</summary>
public interface IMediaSessionSource : IDisposable
{
    /// <summary>Raised, on any thread, when the session being followed changes track or starts or stops
    /// playing. <c>null</c> means no session has anything to say.</summary>
    event EventHandler<MediaSessionState?>? StateChanged;

    /// <summary>Starts watching. Returns false when media sessions are unavailable here, which is an
    /// expected outcome: the analysis then falls back on the silence and gap rules.</summary>
    Task<bool> StartAsync();
}

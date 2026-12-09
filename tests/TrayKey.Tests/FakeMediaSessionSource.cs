// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A media session the test speaks for: <see cref="Report"/> is what Windows would have announced.</summary>
internal sealed class FakeMediaSessionSource : IMediaSessionSource
{
    public event EventHandler<MediaSessionState?>? StateChanged;

    public Task<bool> StartAsync() => Task.FromResult(true);

    public void Report(MediaSessionState? state) => StateChanged?.Invoke(this, state);

    public void Dispose()
    {
    }
}

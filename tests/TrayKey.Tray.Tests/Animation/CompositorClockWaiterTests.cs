// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>What the compositor's wait gave back: a tick, a timeout, or a reason to hold off (the display is off or the window is covered).</summary>
public class CompositorClockWaiterTests
{
    [Theory]
    [InlineData(0u, 1u, "Tick")]                    // the clock ticked (what the call returns in practice)
    [InlineData(1u, 1u, "Tick")]                    // WAIT_OBJECT_0 + count: what its documentation's sample treats as the tick
    [InlineData(0x102u, 1u, "Timeout")]             // WAIT_TIMEOUT
    [InlineData(0xFFFFFFFFu, 1u, "Backoff")]        // WAIT_FAILED, or an NTSTATUS error
    [InlineData(0xC0000001u, 1u, "Backoff")]        // an NTSTATUS: the display is off
    [InlineData(0x80u, 1u, "Backoff")]              // WAIT_ABANDONED_0
    [InlineData(2u, 1u, "Backoff")]                 // nothing the call is meant to give
    public void TheResult_IsClassified(uint result, uint count, string expected)
    {
        Assert.Equal(Enum.Parse<FrameWait>(expected), CompositorClockWaiter.Classify(result, count));
    }
}

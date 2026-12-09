// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;

namespace TrayKey.Tray.Tests;

/// <summary>A screen that cannot be copied because the PC is locked is told apart from every other failure of the copy; a test host cannot
/// make Windows refuse the copy, so the classification is what is tested.</summary>
public class ScreenUnavailableExceptionTests
{
    [Fact]
    public void TheHandleIsInvalid_IsALockedOrSwitchedOffScreen()
    {
        Assert.True(ScreenUnavailableException.IsCausedBy(new Win32Exception(6)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(1400)]
    public void AnyOtherWindowsError_IsNot(int code)
    {
        Assert.False(ScreenUnavailableException.IsCausedBy(new Win32Exception(code)));
    }

    [Fact]
    public void TheExplanation_SaysWhatToDo()
    {
        Assert.Contains("locked", ScreenUnavailableException.Explanation, StringComparison.Ordinal);
        Assert.Contains("Unlock it", ScreenUnavailableException.Explanation, StringComparison.Ordinal);
        Assert.Equal(ScreenUnavailableException.Explanation, new ScreenUnavailableException().Message);
    }

    [Fact]
    public void TheFailureItWraps_IsKept()
    {
        var windows = new Win32Exception(6);

        var exception = new ScreenUnavailableException(ScreenUnavailableException.Explanation, windows);

        Assert.Same(windows, exception.InnerException);
    }
}

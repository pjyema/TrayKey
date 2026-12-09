// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

public class ScrollBarPreferenceSubscriptionTests
{
    [Fact]
    public void ADisposedSubscription_TakesTheHandlerOffOnce_HoweverOftenItIsDisposed()
    {
        int removed = 0;
        var subscription = new ScrollBarPreference.Subscription(() => removed++);

        subscription.Dispose();
        subscription.Dispose();

        Assert.Equal(1, removed);
    }

    [Theory]
    [InlineData(typeof(COMException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(NotImplementedException))]
    public void WindowsRefusingToTakeTheHandlerOff_IsNotAnError(Type failure)
    {
        var subscription = new ScrollBarPreference.Subscription(() => throw (Exception)Activator.CreateInstance(failure)!);

        subscription.Dispose();
        subscription.Dispose();
    }

    [Fact]
    public void AnythingElseIsStillABug()
    {
        var subscription = new ScrollBarPreference.Subscription(() => throw new ArgumentException("not a Windows refusal"));

        Assert.Throws<ArgumentException>(subscription.Dispose);
    }
}

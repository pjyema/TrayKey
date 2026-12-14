// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The one update window the app keeps: made when first told something, brought forward when told again, gone when closed, and not
/// opened again by the end of a download the person cancelled by closing it. It builds windows, so it runs on a machine nobody is using.</summary>
[Collection(WindowsCollection.Name)]
public sealed class UpdateHostTests
{
    private static ReleaseInfo Release => UpdateWindowTests.Release();

    private static UpdateHost Host(List<string>? toasts = null) => new(
        "1.0.1", message => toasts?.Add(message), window =>
        {
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(-32000, -32000);
            window.ShowInTaskbar = false;
            window.Opacity = 0;
        });

    [Fact]
    public void TheWindowIsMadeWhenFirstNeeded_AndNeverTwice()
    {
        using UpdateHost host = Host();
        Assert.False(host.IsOpen);

        host.Offer(Release, canInstall: true);
        UpdateWindow? first = host.Window;
        host.Offer(Release, canInstall: true);

        Assert.True(host.IsOpen);
        Assert.NotNull(first);
        Assert.Same(first, host.Window);
    }

    [Fact]
    public void WhatThePersonChoosesInTheWindow_ReachesWhoeverListens()
    {
        using UpdateHost host = Host();
        List<UpdateChoice> chosen = [];
        host.Chosen += (_, choice) => chosen.Add(choice);
        host.Offer(Release, canInstall: true);

        host.Window!.InstallButton.PerformClick();
        host.Window.SkipButton.PerformClick();

        Assert.Equal([UpdateChoice.Install, UpdateChoice.Skip], chosen);
    }

    [Fact]
    public void ClosingTheWindow_LeavesNothingHeld_AndTheNextOfferMakesANewOne()
    {
        using UpdateHost host = Host();
        host.Offer(Release, canInstall: true);
        UpdateWindow first = host.Window!;

        first.Close();

        Assert.False(host.IsOpen);
        Assert.True(first.IsDisposed);

        host.Offer(Release, canInstall: true);

        Assert.True(host.IsOpen);
        Assert.NotSame(first, host.Window);
    }

    [Fact]
    public void ADownloadCancelledByClosingTheWindow_DoesNotOpenItAgain_WhenItReportsBack()
    {
        using UpdateHost host = Host();
        List<UpdateChoice> chosen = [];
        host.Chosen += (_, choice) => chosen.Add(choice);
        host.Offer(Release, canInstall: true);
        host.Downloading(new DownloadProgress(10, 100));

        host.Window!.Close();
        host.Downloading(new DownloadProgress(20, 100));      // a report already on its way
        host.Offer(Release, canInstall: true);      // the cancelled download's way of ending

        Assert.Equal([UpdateChoice.Cancel], chosen);
        Assert.False(host.IsOpen);

        host.Offer(Release, canInstall: true);      // the next time the person asks

        Assert.True(host.IsOpen);
    }

    [Fact]
    public void AFailureAfterTheWindowWasClosedByTheCancel_IsSwallowedToo_ButAnyOtherIsShown()
    {
        using UpdateHost host = Host();
        host.Offer(Release, canInstall: true);
        host.Downloading(new DownloadProgress(10, 100));
        host.Window!.Close();

        host.Failed(UpdateFailure.DownloadStopped, Release);

        Assert.False(host.IsOpen);

        host.Failed(UpdateFailure.DownloadStopped, Release);

        Assert.True(host.IsOpen);
        Assert.Equal(UpdateStage.Failed, host.Window!.Stage);
    }

    [Fact]
    public void AWindowClosedWhileVerifying_StillShowsAFailureThatFollows()
    {
        using UpdateHost host = Host();
        host.Offer(Release, canInstall: true);
        host.Downloading(new DownloadProgress(100, 100));
        host.Verifying();
        host.Window!.Close();

        host.Failed(UpdateFailure.ChecksumFailed, Release);

        Assert.True(host.IsOpen);
    }

    [Fact]
    public void TheStagesFollowWhatTheControllerSays()
    {
        using UpdateHost host = Host();

        host.Offer(Release, canInstall: true);
        Assert.Equal(UpdateStage.Offer, host.Window!.Stage);
        host.Downloading(new DownloadProgress(10, 100));
        Assert.Equal(UpdateStage.Downloading, host.Window.Stage);
        host.Verifying();
        Assert.Equal(UpdateStage.Verifying, host.Window.Stage);
        host.Closing();
        Assert.Equal(UpdateStage.Closing, host.Window.Stage);
    }

    [Fact]
    public void TheResultsOfAnEarlierUpdate_AreToasts_NotWindows()
    {
        using var english = LanguageScope.Use(UiLanguage.English);
        List<string> toasts = [];
        using UpdateHost host = Host(toasts);

        host.Updated("1.5.0");
        host.DidNotInstall("1.6.0");

        Assert.Equal(["Updated to version 1.5.0", "The update to version 1.6.0 did not install."], toasts);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public void ALanguageChange_ReachesTheOpenWindow_AndIsHarmlessWithNone()
    {
        using UpdateHost host = Host();
        host.ApplyText();
        host.Offer(Release, canInstall: true);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            host.ApplyText();

            Assert.Equal("Actualizar TrayKey", host.Window!.Text);
        }
    }
}

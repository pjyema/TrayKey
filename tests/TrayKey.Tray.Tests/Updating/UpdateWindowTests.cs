// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The update window: what each stage shows and which buttons it has, what the buttons answer, which button Enter and Esc press, and that
/// closing it answers too. It builds a window, so it runs on a machine nobody is using.</summary>
[Collection(WindowsCollection.Name)]
public sealed class UpdateWindowTests
{
    internal static ReleaseInfo Release(string version = "1.5.0", string notes = "Fixes the chord names.\nFaster start.", long size = 52_788_881)
    {
        string name = $"TrayKey-{version}-setup.exe";
        return new ReleaseInfo(
            version, ReleaseLinks.PageFor("v" + version)!, notes,
            new ReleaseAsset(name, ReleaseLinks.DownloadFor("v" + version, name)!, size), null);
    }

    private static UpdateWindow Shown(UpdateWindow window) => OffScreen.Shown(window);

    private static List<string> Visible(UpdateWindow window) => [.. new[]
        {
            ("install", window.InstallButton), ("skip", window.SkipButton), ("later", window.LaterButton),
            ("cancel", window.DownloadCancelButton), ("again", window.TryAgainButton), ("page", window.ReleasePageButton),
            ("close", window.FailureCloseButton),
        }.Where(entry => entry.Item2.Visible).Select(entry => entry.Item1)];

    [Fact]
    public void TheOffer_SaysWhatIsNewAndWhatInstallingDoes_AndHasTheThreeAnswers()
    {
        using var english = LanguageScope.Use(UiLanguage.English);
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));

        window.ShowOffer(Release(), installable: true);

        Assert.Equal("Update TrayKey", window.Text);
        Assert.Equal(UpdateStage.Offer, window.Stage);
        Assert.Equal(["install", "skip", "later"], Visible(window));
        Assert.True(window.ReleaseLink.Visible);
        Assert.False(window.Bar.Visible);
        Assert.Contains("Fixes the chord names.", window.NotesLabel.Text, StringComparison.Ordinal);
        Assert.Same(window.InstallButton, window.AcceptButton);
        Assert.Same(window.LaterButton, window.CancelButton);
        Assert.Equal(FluentButtonKind.Accent, window.InstallButton.Kind);
        Assert.Contains(window.Controls.OfType<Label>(), label => label.Text == "Version 1.5.0 is available");
        Assert.Contains(window.Controls.OfType<Label>(), label =>
            label.Text == "You have version 1.0.1. Installing downloads about 53 MB from GitHub, closes TrayKey, updates it and starts it again. " +
                "Your settings stay as they are.");
    }

    [Fact]
    public void ARelease_WithNoNotes_SaysSo()
    {
        using var english = LanguageScope.Use(UiLanguage.English);
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));

        window.ShowOffer(Release(notes: "  \n "), installable: true);

        Assert.Equal("This release has no notes.", window.NotesLabel.Text);
    }

    [Fact]
    public void ACopyThatCannotInstall_IsOfferedOnlyTheReleasePage_AndSaysWhy()
    {
        using var english = LanguageScope.Use(UiLanguage.English);
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));

        window.ShowOffer(Release(), installable: false);

        Assert.Equal(["skip", "later", "page"], Visible(window));
        Assert.False(window.InstallButton.Visible);
        Assert.False(window.ReleaseLink.Visible);
        Assert.Equal(FluentButtonKind.Accent, window.ReleasePageButton.Kind);
        Assert.Same(window.ReleasePageButton, window.AcceptButton);
        Assert.Contains(
            window.Controls.OfType<Label>(), label => label.Text.StartsWith("This copy was not installed with Setup", StringComparison.Ordinal));
    }

    [Fact]
    public void TheButtons_AnswerWhatTheyAreCalled()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);
        List<UpdateChoice> chosen = [];
        window.Chosen += (_, choice) => chosen.Add(choice);

        window.InstallButton.PerformClick();
        window.OpenReleasePage();

        Assert.Equal([UpdateChoice.Install, UpdateChoice.OpenReleasePage], chosen);
        Assert.False(window.IsDisposed);
    }

    [Theory]
    [InlineData("skip", "Skip")]
    [InlineData("later", "Later")]
    public void SkipAndLater_AnswerOnce_AndCloseTheWindow(string button, string answer)
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);
        List<UpdateChoice> chosen = [];
        window.Chosen += (_, choice) => chosen.Add(choice);

        (button == "skip" ? window.SkipButton : window.LaterButton).PerformClick();

        Assert.Equal([Enum.Parse<UpdateChoice>(answer)], chosen);
        Assert.False(window.Visible);
    }

    [Fact]
    public void ClosingTheWindow_IsLater_ButWhileDownloadingItIsCancel()
    {
        using UpdateWindow offered = Shown(new UpdateWindow("1.0.1"));
        offered.ShowOffer(Release(), installable: true);
        List<UpdateChoice> chosen = [];
        offered.Chosen += (_, choice) => chosen.Add(choice);

        offered.Close();

        Assert.Equal([UpdateChoice.Later], chosen);

        using UpdateWindow downloading = Shown(new UpdateWindow("1.0.1"));
        downloading.ShowOffer(Release(), installable: true);
        downloading.ShowDownloading(new DownloadProgress(10, 100));
        downloading.Chosen += (_, choice) => chosen.Add(choice);

        downloading.Close();

        Assert.Equal([UpdateChoice.Later, UpdateChoice.Cancel], chosen);
    }

    [Fact]
    public void WhileDownloading_TheBarShowsThePercent_ThereIsOnlyCancel_AndEscPressesIt()
    {
        using var english = LanguageScope.Use(UiLanguage.English);
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);

        window.ShowDownloading(new DownloadProgress(21_115_552, 52_788_881));

        Assert.Equal(UpdateStage.Downloading, window.Stage);
        Assert.Equal(39, window.Bar.Percent);      // 21,115,552 of 52,788,881 is a hair under 40 %, and the bar never reads ahead
        Assert.True(window.Bar.Visible);
        Assert.Equal("Downloading… 21.1 of 52.8 MB", window.StatusLabel.Text);
        Assert.Equal(["cancel"], Visible(window));
        Assert.Same(window.DownloadCancelButton, window.CancelButton);
        Assert.Null(window.AcceptButton);
        List<UpdateChoice> chosen = [];
        window.Chosen += (_, choice) => chosen.Add(choice);

        window.DownloadCancelButton.PerformClick();

        Assert.Equal([UpdateChoice.Cancel], chosen);
        Assert.True(window.Visible);
    }

    [Fact]
    public void AReportInsideTheStage_ChangesTheBarAndItsLine_AndNothingElse()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);
        window.ShowDownloading(new DownloadProgress(0, 52_788_881));
        Size size = window.Size;
        Rectangle bar = window.Bar.Bounds;

        window.ShowDownloading(new DownloadProgress(26_394_441, 52_788_881));

        Assert.Equal(50, window.Bar.Percent);
        Assert.Equal(size, window.Size);
        Assert.Equal(bar, window.Bar.Bounds);
    }

    [Fact]
    public void AfterTheDownload_TheBarIsFull_AndThereIsNothingToPress()
    {
        using var english = LanguageScope.Use(UiLanguage.English);
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);
        window.ShowDownloading(new DownloadProgress(10, 100));

        window.ShowVerifying();

        Assert.Equal(100, window.Bar.Percent);
        Assert.Equal("Checking the download…", window.StatusLabel.Text);
        Assert.Empty(Visible(window));

        window.ShowClosing();

        Assert.Equal("Closing TrayKey to install the update…", window.StatusLabel.Text);
        Assert.Empty(Visible(window));
    }

    [Theory]
    [InlineData("DownloadStopped", new[] { "again", "page", "close" })]
    [InlineData("ChecksumFailed", new[] { "page", "close" })]
    [InlineData("SetupNotStarted", new[] { "page", "close" })]
    [InlineData("NotInstalledCopy", new[] { "page", "close" })]
    public void AFailure_IsAProblemLineWithAWayForward_AndTryAgainOnlyWhereItCouldWork(string reason, string[] buttons)
    {
        var failure = Enum.Parse<UpdateFailure>(reason);
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);
        window.ShowDownloading(new DownloadProgress(10, 100));

        window.ShowFailed(failure, Release());

        Assert.Equal(UpdateStage.Failed, window.Stage);
        Assert.True(window.ProblemLabel.Visible);
        Assert.Equal(UpdateWords.Failure(failure), window.ProblemLabel.Text);
        Assert.Equal(WindowsTheme.Palette.Problem, window.ProblemLabel.ForeColor);
        Assert.False(window.Bar.Visible);
        Assert.Equal(buttons, Visible(window));
        Assert.Same(window.FailureCloseButton, window.CancelButton);
    }

    [Fact]
    public void TryAgain_AsksToInstallAgain_AndTheReleasePageButtonOpensThePage()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowFailed(UpdateFailure.DownloadStopped, Release());
        List<UpdateChoice> chosen = [];
        window.Chosen += (_, choice) => chosen.Add(choice);

        window.TryAgainButton.PerformClick();
        window.ReleasePageButton.PerformClick();

        Assert.Equal([UpdateChoice.Install, UpdateChoice.OpenReleasePage], chosen);
        Assert.Same(window.TryAgainButton, window.AcceptButton);
    }

    [Fact]
    public void AnOfferAfterAFailure_IsTheOfferAgain_WithItsOwnButtons()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowFailed(UpdateFailure.ChecksumFailed, Release());

        window.ShowOffer(Release(), installable: true);

        Assert.Equal(["install", "skip", "later"], Visible(window));
        Assert.False(window.ProblemLabel.Visible);
    }

    [Fact]
    public void TheWindow_FitsTheWorkingArea_AndKeepsItsWidth_AtEveryStage()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.WorkingArea = new Rectangle(0, 0, 1024, 600);
        window.ShowOffer(Release(notes: string.Join('\n', Enumerable.Range(1, 80).Select(line => $"Line {line} of the notes"))), installable: true);
        int width = window.Width;

        Assert.True(window.Height <= window.WorkingArea.Height);
        Assert.True(window.NotesViewport.Scrolls);

        window.ShowDownloading(new DownloadProgress(1, 2));
        Assert.Equal(width, window.Width);
        window.ShowFailed(UpdateFailure.SetupNotStarted, Release());
        Assert.Equal(width, window.Width);
        Assert.True(window.Height <= window.WorkingArea.Height);
    }

    [Fact]
    public void TheWords_FollowTheLanguage_AndComeBackWithIt()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));
        window.ShowOffer(Release(), installable: true);
        window.ShowDownloading(new DownloadProgress(10, 100));

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();

            Assert.Equal("Actualizar TrayKey", window.Text);
            Assert.Equal("Cancelar", window.DownloadCancelButton.Text);
            Assert.StartsWith("Descargando…", window.StatusLabel.Text, StringComparison.Ordinal);
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            window.ApplyText();

            Assert.Equal("Update TrayKey", window.Text);
            Assert.Equal("Cancel", window.DownloadCancelButton.Text);
        }
    }

    [Fact]
    public void AReleaseNote_WithAnAmpersand_IsShownAsItIs()
    {
        using UpdateWindow window = Shown(new UpdateWindow("1.0.1"));

        window.ShowOffer(Release(notes: "Chords & keys"), installable: true);

        Assert.False(window.NotesLabel.UseMnemonic);
        Assert.Equal("Chords & keys", window.NotesLabel.Text);
    }
}

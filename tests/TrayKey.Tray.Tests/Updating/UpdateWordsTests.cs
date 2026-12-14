// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The update window's figures and failure sentences, which are pure and need no window.</summary>
public sealed class UpdateWordsTests
{
    [Theory]
    [InlineData(52_788_881L, "53")]
    [InlineData(1_499_999L, "1")]
    [InlineData(1_500_000L, "2")]
    [InlineData(0L, "1")]
    [InlineData(-5L, "1")]
    public void ASizeIsAWholeNumberOfMegabytes_NeverUnderOne(long bytes, string expected) =>
        Assert.Equal(expected, UpdateWords.WholeMegabytes(bytes));

    [Theory]
    [InlineData(12_399_999L, true, "12.3")]
    [InlineData(12_399_999L, false, "12.4")]
    [InlineData(52_788_881L, false, "52.8")]
    [InlineData(0L, true, "0.0")]
    [InlineData(-1L, true, "0.0")]
    public void ASizeHasOneDecimal_RoundedDownWhileItGrows_AndKeepsItsPointInEveryLanguage(long bytes, bool roundDown, string expected)
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal(expected, UpdateWords.TenthsOfMegabytes(bytes, roundDown));
        }
    }

    [Fact]
    public void TheDownloadLine_SaysHowMuchHasComeOfHowMuch()
    {
        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal("Downloading… 12.3 of 52.8 MB", UpdateWords.Downloading(new DownloadProgress(12_399_999, 52_788_881)));
        }

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Descargando… 12.3 de 52.8 MB", UpdateWords.Downloading(new DownloadProgress(12_399_999, 52_788_881)));
        }
    }

    [Fact]
    public void EveryWayAnUpdateFails_HasASentenceOfItsOwn_InBothLanguages()
    {
        foreach (UiLanguage language in new[] { UiLanguage.English, UiLanguage.Spanish })
        {
            using (LanguageScope.Use(language))
            {
                string[] sentences = [.. Enum.GetValues<UpdateFailure>().Select(UpdateWords.Failure)];

                Assert.All(sentences, sentence => Assert.False(string.IsNullOrWhiteSpace(sentence)));
                Assert.Equal(sentences.Length, sentences.Distinct().Count());
            }
        }
    }

    [Theory]
    [InlineData("DownloadStopped", true)]
    [InlineData("ChecksumFailed", false)]
    [InlineData("SetupNotStarted", false)]
    [InlineData("NotInstalledCopy", false)]
    public void OnlyAStoppedDownloadOffersAnotherTry(string failure, bool expected) =>
        Assert.Equal(expected, UpdateWords.CanTryAgain(Enum.Parse<UpdateFailure>(failure)));
}

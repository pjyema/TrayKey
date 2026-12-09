// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class ReleaseLinksTests
{
    [Fact]
    public void ThePageOfATag_IsUnderThisRepositorysReleases()
    {
        Uri? page = ReleaseLinks.PageFor("v1.5.0");

        Assert.Equal("https://github.com/pjyema/TrayKey/releases/tag/v1.5.0", page?.AbsoluteUri);
        Assert.True(ReleaseLinks.IsReleasePage(page));
        Assert.Equal("https://github.com/pjyema/TrayKey/releases/tag/v1.0.0-beta.12", ReleaseLinks.PageFor("v1.0.0-beta.12")?.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1.0.0/../../evil")]
    [InlineData("v1.0.0?x=1")]
    [InlineData("v1.0.0#top")]
    [InlineData("v1 0")]
    [InlineData("%2e%2e")]
    public void ATagThatIsNotPlain_GivesNoPage(string? tag)
    {
        Assert.Null(ReleaseLinks.PageFor(tag));
        Assert.Null(ReleaseLinks.DownloadFor(tag, "SHA256SUMS.txt"));
        Assert.Null(ReleaseLinks.DownloadFor("v1.0.0", tag));
    }

    [Theory]
    [InlineData("https://github.com/pjyema/TrayKey/releases")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/tag/v1.5.0")]
    [InlineData("https://GitHub.com/pjyema/TrayKey/releases/tag/v1.0.0-beta.12")]
    public void ReleasePages_AreRecognised(string address) => Assert.True(ReleaseLinks.IsReleasePage(new Uri(address)));

    [Theory]
    [InlineData("http://github.com/pjyema/TrayKey/releases")]
    [InlineData("https://github.com.evil.example/pjyema/TrayKey/releases")]
    [InlineData("https://evil.example/pjyema/TrayKey/releases")]
    [InlineData("https://user:secret@github.com/pjyema/TrayKey/releases")]
    [InlineData("https://github.com:8443/pjyema/TrayKey/releases")]
    [InlineData("https://github.com/pjyema/TrayKey/releases?next=https://evil.example")]
    [InlineData("https://github.com/pjyema/TrayKey/releases#x")]
    [InlineData("https://github.com/pjyema/TrayKey")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/../../evil/repo/releases")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/tag/v1/extra")]
    [InlineData("https://github.com/pjyema/TrayKey-fork/releases")]
    [InlineData("https://github.com/Someone/TrayKey/releases")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/download/v1.5.0/TrayKey-1.5.0-setup.exe")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("ms-settings:sound")]
    public void EverythingElse_IsNotAReleasePage(string address) => Assert.False(ReleaseLinks.IsReleasePage(new Uri(address)));

    [Fact]
    public void NoAddressAndARelativeOneAreNotReleasePages()
    {
        Assert.False(ReleaseLinks.IsReleasePage(null));
        Assert.False(ReleaseLinks.IsReleasePage(new Uri("/pjyema/TrayKey/releases", UriKind.Relative)));
    }

    [Fact]
    public void ADownload_IsBuiltFromTheTagAndRecognisedOnlyInThatForm()
    {
        Uri? file = ReleaseLinks.DownloadFor("v1.5.0", "SHA256SUMS.txt");

        Assert.Equal("https://github.com/pjyema/TrayKey/releases/download/v1.5.0/SHA256SUMS.txt", file?.AbsoluteUri);
        Assert.True(ReleaseLinks.IsReleaseDownload(file));
        Assert.False(ReleaseLinks.IsReleaseDownload(new Uri("https://evil.example/pjyema/TrayKey/releases/download/v1.5.0/a.exe")));
        Assert.False(ReleaseLinks.IsReleasePage(file));
    }
}

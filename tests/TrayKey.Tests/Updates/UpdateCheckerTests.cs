// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Net;
using TrayKey.Updates;

namespace TrayKey.Tests;

public class UpdateCheckerTests
{
    private const string Running = "1.0.0-beta.12";

    private static Task<UpdateCheckResult> Check(FakeGitHubHandler handler, string current = Running) =>
        new UpdateChecker(() => handler, disposeHandler: false).CheckAsync(current, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ANewerRelease_IsReportedWithItsPageNotesAndFiles()
    {
        UpdateCheckResult result = await Check(FakeGitHubHandler.ReplyingWithFixture("updates-latest-newer.json"));

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
        ReleaseInfo release = result.Release!;
        Assert.Equal("1.5.0", release.Version);
        Assert.Equal("https://github.com/pjyema/TrayKey/releases/tag/v1.5.0", release.PageUrl.AbsoluteUri);
        Assert.Contains("Something new.", release.Notes, StringComparison.Ordinal);
        Uri installer = ReleaseLinks.DownloadFor("v1.5.0", "TrayKey-1.5.0-setup.exe")!;
        Assert.Equal(new ReleaseAsset("TrayKey-1.5.0-setup.exe", installer, 91000000), release.Installer);
        Assert.Equal(new ReleaseAsset("SHA256SUMS.txt", ReleaseLinks.DownloadFor("v1.5.0", "SHA256SUMS.txt")!, 198), release.Checksums);
    }

    [Fact]
    public async Task NoAddressInTheResponseIsUsed()
    {
        // The fixture's html_url and the installer's browser_download_url point at evil.example.
        UpdateCheckResult result = await Check(FakeGitHubHandler.ReplyingWithFixture("updates-latest-newer.json"));

        Assert.True(ReleaseLinks.IsReleasePage(result.Release!.PageUrl));
        Assert.True(ReleaseLinks.IsReleaseDownload(result.Release.Installer!.DownloadUrl));
        Assert.True(ReleaseLinks.IsReleaseDownload(result.Release.Checksums!.DownloadUrl));
    }

    [Fact]
    public async Task TheRequest_IsOneHttpsGetToTheLatestReleaseCarryingNothingButTheAppAndItsVersion()
    {
        var handler = FakeGitHubHandler.ReplyingWithFixture("updates-latest-same.json");

        await Check(handler);

        HttpRequestMessage request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.github.com/repos/pjyema/TrayKey/releases/latest", request.RequestUri!.AbsoluteUri);
        Assert.Equal("TrayKey/1.0.0-beta.12", request.Headers.UserAgent.ToString());
        Assert.Null(request.Headers.Authorization);
        Assert.Null(request.Content);
        // Only these two headers are set by the checker: no cookie, no token, no identifier of the person or the machine.
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(header => header.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheUserAgent_DropsBuildMetadata()
    {
        var handler = FakeGitHubHandler.ReplyingWithFixture("updates-latest-same.json");

        await Check(handler, "1.0.0-beta.12+4e79bd8a1c2f");

        Assert.Equal("TrayKey/1.0.0-beta.12", handler.Requests.Single().Headers.UserAgent.ToString());
    }

    [Theory]
    [InlineData("updates-latest-same.json", Running)]
    [InlineData("updates-latest-older.json", Running)]
    [InlineData("updates-latest-same.json", "1.0.0")]
    [InlineData("updates-latest-newer.json", "1.5.0")]
    [InlineData("updates-latest-newer.json", "2.0.0")]
    public async Task ARelease_ThatIsNotNewer_IsUpToDate(string fixture, string current)
    {
        UpdateCheckResult result = await Check(FakeGitHubHandler.ReplyingWithFixture(fixture), current);

        Assert.Equal(UpdateOutcome.UpToDate, result.Outcome);
        Assert.Null(result.Release);
    }

    [Theory]
    [InlineData("1.0.0-beta.9")]
    [InlineData("1.0.0")]
    [InlineData("1.1.0")]
    public async Task ABetaOrAnOlderReleaseIsOlderThanTheLatest(string current)
    {
        UpdateCheckResult result = await Check(FakeGitHubHandler.ReplyingWithFixture("updates-latest-newer.json"), current);

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
    }

    [Fact]
    public async Task ABetaIsOlderThanItsOwnRelease()
    {
        var handler = FakeGitHubHandler.Replying(HttpStatusCode.OK, """{"tag_name":"v1.0.0","draft":false,"prerelease":false}""");

        UpdateCheckResult result = await Check(handler, "1.0.0-beta.12");

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
        Assert.Null(result.Release!.Installer);
        Assert.Null(result.Release.Checksums);
        Assert.Equal(string.Empty, result.Release.Notes);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.NoContent)]
    public async Task AnAnswerThatIsNotOk_IsCouldNotCheck(HttpStatusCode status)
    {
        UpdateCheckResult result = await Check(FakeGitHubHandler.Replying(status, "{\"message\":\"Not Found\"}"));

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
        Assert.Null(result.Release);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("<html>Sign in</html>")]
    [InlineData("[]")]
    [InlineData("\"v9.0.0\"")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":42}""")]
    [InlineData("""{"tag_name":"latest"}""")]
    [InlineData("""{"tag_name":"v9.0.0","draft":true}""")]
    [InlineData("""{"tag_name":"v9.0.0","prerelease":true}""")]
    [InlineData("{\"tag_name\":\"v9.0.0")]
    public async Task AReplyThatIsNotAPublishedRelease_IsCouldNotCheck(string body)
    {
        UpdateCheckResult result = await Check(FakeGitHubHandler.Replying(HttpStatusCode.OK, body));

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
    }

    [Theory]
    [InlineData("updates-latest-prerelease.json")]
    [InlineData("updates-latest-hostile-tag.json")]
    [InlineData("updates-latest-no-tag.json")]
    public async Task TheFixturesThatAreNotUsable_AreCouldNotCheck(string fixture)
    {
        UpdateCheckResult result = await Check(FakeGitHubHandler.ReplyingWithFixture(fixture));

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
    }

    [Fact]
    public async Task AnAssetWithAnUnexpectedEntry_IsLeftOut_NotAFailure()
    {
        var handler = FakeGitHubHandler.Replying(HttpStatusCode.OK, """
            {"tag_name":"v1.5.0","assets":[
              {"name":"TrayKey-1.5.0-setup.exe","size":"big"},
              {"name":"SHA256SUMS.txt","size":-1},
              7,
              {"name":null}]}
            """);

        UpdateCheckResult result = await Check(handler);

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
        Assert.Null(result.Release!.Installer);
        Assert.Null(result.Release.Checksums);
    }

    [Fact]
    public async Task AnAssetsDigest_IsReadAsItsSha256()
    {
        string hash = new string('a', 32) + new string('0', 32);
        var handler = FakeGitHubHandler.Replying(HttpStatusCode.OK, $$"""
            {"tag_name":"v1.5.0","assets":[
              {"name":"TrayKey-1.5.0-setup.exe","size":10,"digest":"sha256:{{hash}}"},
              {"name":"SHA256SUMS.txt","size":198,"digest":"sha256:{{hash.ToUpperInvariant()}}"}]}
            """);

        UpdateCheckResult result = await Check(handler);

        Assert.Equal(hash, result.Release!.Installer!.Sha256);
        Assert.Equal(hash, result.Release.Checksums!.Sha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"digest\":null,")]
    [InlineData("\"digest\":7,")]
    [InlineData("\"digest\":\"sha1:0123456789abcdef0123456789abcdef01234567\",")]
    [InlineData("\"digest\":\"sha256:abc\",")]
    [InlineData("\"digest\":\"sha256:gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg\",")]
    [InlineData("\"digest\":\"0000000000000000000000000000000000000000000000000000000000000000\",")]
    public async Task AMissingOrMalformedDigest_IsNoDigest_NotAFailure(string field)
    {
        var handler = FakeGitHubHandler.Replying(HttpStatusCode.OK,
            "{\"tag_name\":\"v1.5.0\",\"assets\":[{" + field + "\"name\":\"TrayKey-1.5.0-setup.exe\",\"size\":10}]}");

        UpdateCheckResult result = await Check(handler);

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
        Assert.Equal(10, result.Release!.Installer!.Size);
        Assert.Null(result.Release.Installer.Sha256);
    }

    [Fact]
    public async Task TheNotes_AreCapped()
    {
        string body = "{\"tag_name\":\"v1.5.0\",\"body\":\"" + new string('x', 20000) + "\"}";

        UpdateCheckResult result = await Check(FakeGitHubHandler.Replying(HttpStatusCode.OK, body));

        Assert.Equal(8000, result.Release!.Notes.Length);
    }

    [Fact]
    public async Task ARunningVersionThatIsNotAVersion_IsCouldNotCheck_WithoutAskingGitHub()
    {
        var handler = FakeGitHubHandler.ReplyingWithFixture("updates-latest-newer.json");

        UpdateCheckResult result = await Check(handler, "unknown");

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AReplyDeclaredTooLarge_IsCouldNotCheck()
    {
        var handler = new FakeGitHubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[UpdateChecker.MaximumResponseBytes + 1]),
        }));

        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check(handler)).Outcome);
    }

    [Fact]
    public async Task AReplyOfNoDeclaredLength_IsStoppedAtTheCap()
    {
        // A stream that cannot seek has no length for the header, so only reading it can find out how big it is: it never ends.
        var handler = new FakeGitHubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new EndlessStream()),
        }));

        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check(handler)).Outcome);
    }

    [Fact]
    public async Task AFailureOfTheConnection_IsCouldNotCheck()
    {
        var handler = new FakeGitHubHandler((_, _) => throw new HttpRequestException("No such host is known."));

        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check(handler)).Outcome);
    }

    [Fact]
    public async Task AnUnexpectedFailure_IsCouldNotCheckToo()
    {
        var handler = new FakeGitHubHandler((_, _) => throw new InvalidOperationException("anything"));

        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check(handler)).Outcome);
    }

    [Fact]
    public async Task ASlowAnswer_IsCancelledWhenTheCallerGivesUp_AndIsCouldNotCheck()
    {
        var handler = new FakeGitHubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(50));

        UpdateCheckResult result = await new UpdateChecker(() => handler, disposeHandler: false).CheckAsync(Running, cancel.Token);

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
    }

    [Fact]
    public void TheLimits_AreTenSecondsAndAQuarterOfAMegabyte_ForOneHttpsAddress()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), UpdateChecker.Timeout);
        Assert.Equal(256 * 1024, UpdateChecker.MaximumResponseBytes);
        Assert.Equal("https", UpdateChecker.LatestReleaseUrl.Scheme);
        Assert.Equal("api.github.com", UpdateChecker.LatestReleaseUrl.Host);
    }

    [Fact]
    public void TheHandlerTheTrayGets_FollowsNoRedirect_KeepsNoCookies_AndHasNoCredentials()
    {
        using SocketsHttpHandler handler = UpdateChecker.MakeHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.Null(handler.Credentials);
        Assert.Null(handler.DefaultProxyCredentials);
        Assert.False(handler.PreAuthenticate);
        Assert.Equal(UpdateChecker.Timeout, handler.ConnectTimeout);
    }

    /// <summary>A body with no length and no end, to show the cap is enforced on what is read and not only on a header.</summary>
    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)'x', offset, count);
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            buffer.Span.Fill((byte)'x');
            return ValueTask.FromResult(buffer.Length);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

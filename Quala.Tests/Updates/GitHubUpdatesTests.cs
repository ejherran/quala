// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using Quala.Core;
using Xunit;

namespace Quala.Tests;

public sealed class GitHubUpdatesTests
{
    [Theory]
    [InlineData("v3.10.0", "3.9.9.0", true)]
    [InlineData("3.21.1", "3.21.0", true)]
    [InlineData("v3.21.0", "3.21.0.0", false)]
    [InlineData("v3.9.9", "3.10.0", false)]
    public async Task ComparesStableVersionsAndOnlyLinksToQuala(string tag, string installed, bool newer)
    {
        using var stub = new ProviderStub(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.github.com/repos/ejherran/quala/releases/latest", request.RequestUri!.AbsoluteUri);
            Assert.Contains("Quala", request.Headers.UserAgent.ToString());
            Assert.Null(request.Headers.Authorization);
            Assert.Null(request.Content);
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,"html_url":"https://example.org/"}""")
            };
        });
        using var http = new HttpClient(stub);
        var release = await new GitHubUpdates(http).LatestAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(release);
        Assert.Equal(newer, release.IsNewerThan(Version.Parse(installed)));
        Assert.Equal($"https://github.com/ejherran/quala/releases/tag/{tag}", release.Page.AbsoluteUri);
        Assert.Equal(1, stub.Calls);
    }

    [Theory]
    [InlineData(200, """{"tag_name":"v4.0.0","prerelease":true,"draft":false}""")]
    [InlineData(200, """{"tag_name":"v4.0.0","prerelease":false,"draft":true}""")]
    [InlineData(200, """{"tag_name":"v4.0.0-rc1","prerelease":false,"draft":false}""")]
    [InlineData(200, """{"tag_name":"v4.0.0/../../evil","prerelease":false,"draft":false}""")]
    [InlineData(200, """{"tag_name":"4.0","prerelease":false,"draft":false}""")]
    [InlineData(200, """{"tag_name":"v4.0.0"}""")]
    [InlineData(200, "not json")]
    [InlineData(302, """{"tag_name":"v4.0.0","prerelease":false,"draft":false}""")]
    [InlineData(403, "")]
    [InlineData(429, "")]
    public async Task UnusableResponseIsDistinctFromUpToDate(int status, string body)
    {
        using var stub = new ProviderStub(_ => new((HttpStatusCode)status) { Content = new StringContent(body) });
        using var http = new HttpClient(stub);
        Assert.Null(await new GitHubUpdates(http).LatestAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TimeoutIsReportedAsUnavailable()
    {
        using var stub = new ProviderStub(_ => throw new TaskCanceledException());
        using var http = new HttpClient(stub);
        Assert.Null(await new GitHubUpdates(http).LatestAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NetworkErrorsDoNotHideCancellation()
    {
        using var stub = new ProviderStub(_ => throw new HttpRequestException());
        using var http = new HttpClient(stub);
        var updates = new GitHubUpdates(http);
        Assert.Null(await updates.LatestAsync(TestContext.Current.CancellationToken));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updates.LatestAsync(new CancellationToken(true)));
    }
}

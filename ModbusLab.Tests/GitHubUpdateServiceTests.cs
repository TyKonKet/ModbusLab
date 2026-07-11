using ModbusLab.Models;
using ModbusLab.Services;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ModbusLab.Tests;

public sealed class GitHubUpdateServiceTests
{
    [Theory]
    [InlineData("v1.2.0", "1.1.0", true)]
    [InlineData("1.2.0", "1.2.0", false)]
    [InlineData("v1.1.9", "1.2.0", false)]
    [InlineData("v1.2.0.1", "1.2.0.0", true)]
    [InlineData("v1.2.0+build.7", "1.1.0", true)]
    public async Task CheckForUpdateAsync_compares_normalized_versions(string tag, string installed, bool shouldNotify)
    {
        var result = await CheckReleaseAsync(tag, new Version(installed));

        Assert.Equal(shouldNotify, result is not null);
    }

    [Fact]
    public async Task CheckForUpdateAsync_returns_release_details_for_a_newer_version()
    {
        var publishedAt = new DateTimeOffset(2026, 7, 10, 12, 30, 0, TimeSpan.Zero);
        var result = await CheckReleaseAsync("v1.2.0", new Version(1, 1, 0), publishedAt: publishedAt);

        Assert.NotNull(result);
        Assert.Equal("1.1.0", result.InstalledVersionDisplay);
        Assert.Equal("1.2.0", result.ReleaseVersionDisplay);
        Assert.Equal("ModbusLab 1.2.0", result.ReleaseName);
        Assert.Equal(new Uri("https://github.com/TyKonKet/ModbusLab/releases/tag/v1.2.0"), result.ReleaseUri);
        Assert.Equal(publishedAt, result.PublishedAt);
    }

    [Theory]
    [InlineData("v1.2")]
    [InlineData("v1.2.0-beta.1")]
    [InlineData("release-1.2.0")]
    [InlineData("v1.two.0")]
    public async Task CheckForUpdateAsync_ignores_invalid_or_non_stable_tags(string tag)
    {
        var result = await CheckReleaseAsync(tag, new Version(1, 0, 0));

        Assert.Null(result);
    }

    [Fact]
    public async Task CheckForUpdateAsync_ignores_the_exact_skipped_version()
    {
        var result = await CheckReleaseAsync("v1.2.0", new Version(1, 1, 0), skippedVersion: "1.2.0");

        Assert.Null(result);
    }

    [Fact]
    public async Task CheckForUpdateAsync_notifies_for_a_version_newer_than_the_skipped_version()
    {
        var result = await CheckReleaseAsync("v1.3.0", new Version(1, 1, 0), skippedVersion: "v1.2.0");

        Assert.NotNull(result);
        Assert.Equal("1.3.0", result.ReleaseVersionDisplay);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task CheckForUpdateAsync_ignores_http_errors(HttpStatusCode statusCode)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)));
        using var httpClient = new HttpClient(handler);
        var service = new GitHubUpdateService(httpClient, TimeSpan.FromSeconds(1));

        var result = await service.CheckForUpdateAsync(true, false, new Version(1, 0, 0), null, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task CheckForUpdateAsync_ignores_transport_errors()
    {
        foreach (var exception in new Exception[] { new HttpRequestException("Network unavailable."), new IOException("Response interrupted.") })
        {
            var handler = new StubHttpMessageHandler((_, _) => Task.FromException<HttpResponseMessage>(exception));
            using var httpClient = new HttpClient(handler);
            var service = new GitHubUpdateService(httpClient, TimeSpan.FromSeconds(1));

            var result = await service.CheckForUpdateAsync(true, false, new Version(1, 0, 0), null, CancellationToken.None);

            Assert.Null(result);
            Assert.Equal(1, handler.RequestCount);
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"tag_name\":\"v1.2.0\",\"html_url\":\"https://example.com/release\"}")]
    public async Task CheckForUpdateAsync_ignores_malformed_or_untrusted_responses(string json)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(json)));
        using var httpClient = new HttpClient(handler);
        var service = new GitHubUpdateService(httpClient, TimeSpan.FromSeconds(1));

        var result = await service.CheckForUpdateAsync(true, false, new Version(1, 0, 0), null, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task CheckForUpdateAsync_times_out_without_throwing()
    {
        var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return ReleaseResponse("v1.2.0");
        });
        using var httpClient = new HttpClient(handler);
        var service = new GitHubUpdateService(httpClient, TimeSpan.FromMilliseconds(20));

        var result = await service.CheckForUpdateAsync(true, false, new Version(1, 0, 0), null, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task CheckForUpdateAsync_does_not_send_a_request_when_checks_are_disabled_or_automated(
        bool automaticallyCheckForUpdates,
        bool isAutomationRun)
    {
        var handler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("No request was expected."));
        using var httpClient = new HttpClient(handler);
        var service = new GitHubUpdateService(httpClient, TimeSpan.FromSeconds(1));

        var result = await service.CheckForUpdateAsync(
            automaticallyCheckForUpdates,
            isAutomationRun,
            new Version(1, 0, 0),
            null,
            CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task CheckForUpdateAsync_sends_required_github_headers()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(GitHubUpdateService.LatestReleaseUri, request.RequestUri);
            Assert.Equal("ModbusLab/1.1.0", request.Headers.UserAgent.ToString());
            Assert.Contains(request.Headers.Accept, item => item.MediaType == "application/vnd.github+json");
            Assert.Equal("2026-03-10", Assert.Single(request.Headers.GetValues("X-GitHub-Api-Version")));
            return Task.FromResult(ReleaseResponse("v1.2.0"));
        });
        using var httpClient = new HttpClient(handler);
        var service = new GitHubUpdateService(httpClient, TimeSpan.FromSeconds(1));

        var result = await service.CheckForUpdateAsync(true, false, new Version(1, 1, 0), null, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public void Existing_project_json_enables_automatic_checks_by_default()
    {
        var project = JsonSerializer.Deserialize<ProjectModel>("{\"Servers\":[]}", ProjectStore.JsonOptions);

        Assert.NotNull(project);
        Assert.True(project.AutomaticallyCheckForUpdates);
        Assert.Null(project.SkippedUpdateVersion);
    }

    private static async Task<UpdateReleaseInfo?> CheckReleaseAsync(
        string tag,
        Version installedVersion,
        string? skippedVersion = null,
        DateTimeOffset? publishedAt = null)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(ReleaseResponse(tag, publishedAt)));
        using var httpClient = new HttpClient(handler);
        var service = new GitHubUpdateService(httpClient, TimeSpan.FromSeconds(1));
        return await service.CheckForUpdateAsync(true, false, installedVersion, skippedVersion, CancellationToken.None);
    }

    private static HttpResponseMessage ReleaseResponse(string tag, DateTimeOffset? publishedAt = null)
    {
        var versionForUrl = tag.TrimStart('v', 'V').Split('+')[0];
        var json = JsonSerializer.Serialize(new
        {
            tag_name = tag,
            name = $"ModbusLab {versionForUrl}",
            html_url = $"https://github.com/TyKonKet/ModbusLab/releases/tag/v{versionForUrl}",
            published_at = publishedAt ?? new DateTimeOffset(2026, 7, 10, 12, 30, 0, TimeSpan.Zero)
        });
        return JsonResponse(json);
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return handler(request, cancellationToken);
        }
    }
}

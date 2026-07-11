using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModbusLab.Services;

internal sealed record UpdateReleaseInfo(
    Version InstalledVersion,
    Version ReleaseVersion,
    string InstalledVersionDisplay,
    string ReleaseVersionDisplay,
    string ReleaseName,
    Uri ReleaseUri,
    DateTimeOffset? PublishedAt);

internal sealed class GitHubUpdateService
{
    internal static readonly Uri LatestReleaseUri = new("https://api.github.com/repos/TyKonKet/ModbusLab/releases/latest");
    private static readonly HttpClient SharedHttpClient = new();
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    private readonly HttpClient _httpClient;
    private readonly TimeSpan _timeout;

    public GitHubUpdateService()
        : this(SharedHttpClient, DefaultTimeout)
    {
    }

    internal GitHubUpdateService(HttpClient httpClient, TimeSpan timeout)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _timeout = timeout > TimeSpan.Zero ? timeout : throw new ArgumentOutOfRangeException(nameof(timeout));
    }

    public async Task<UpdateReleaseInfo?> CheckForUpdateAsync(
        bool automaticallyCheckForUpdates,
        bool isAutomationRun,
        Version installedVersion,
        string? skippedUpdateVersion,
        CancellationToken cancellationToken)
    {
        if (!ShouldCheckForUpdates(automaticallyCheckForUpdates, isAutomationRun))
        {
            return null;
        }

        installedVersion = NormalizeVersion(installedVersion);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ModbusLab", FormatVersion(installedVersion)));
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2026-03-10");

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            var release = await JsonSerializer.DeserializeAsync<GitHubReleaseResponse>(
                stream,
                cancellationToken: timeoutCts.Token).ConfigureAwait(false);
            return EvaluateRelease(installedVersion, skippedUpdateVersion, release);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or NotSupportedException or OperationCanceledException)
        {
            return null;
        }
    }

    internal static bool ShouldCheckForUpdates(bool automaticallyCheckForUpdates, bool isAutomationRun)
    {
        return automaticallyCheckForUpdates && !isAutomationRun;
    }

    internal static Version GetInstalledVersion()
    {
        return NormalizeVersion(typeof(GitHubUpdateService).Assembly.GetName().Version ?? new Version(0, 0, 0, 0));
    }

    internal static Version NormalizeVersion(Version version)
    {
        return new Version(
            version.Major,
            Math.Max(0, version.Minor),
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));
    }

    internal static string FormatVersion(Version version)
    {
        version = NormalizeVersion(version);
        return version.Revision > 0
            ? $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"
            : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    internal static bool TryParseVersionTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var value = tag.Trim();
        if (value.StartsWith('v') || value.StartsWith('V'))
        {
            value = value[1..];
        }

        var metadataIndex = value.IndexOf('+');
        if (metadataIndex >= 0)
        {
            value = value[..metadataIndex];
        }

        if (value.Contains('-'))
        {
            return false;
        }

        var parts = value.Split('.');
        if (parts.Length is < 3 or > 4)
        {
            return false;
        }

        var numbers = new int[4];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]) || numbers[index] < 0)
            {
                return false;
            }
        }

        version = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    private static UpdateReleaseInfo? EvaluateRelease(
        Version installedVersion,
        string? skippedUpdateVersion,
        GitHubReleaseResponse? release)
    {
        if (release is null ||
            !TryParseVersionTag(release.TagName, out var releaseVersion) ||
            releaseVersion <= installedVersion)
        {
            return null;
        }

        if (TryParseVersionTag(skippedUpdateVersion, out var skippedVersion) && skippedVersion == releaseVersion)
        {
            return null;
        }

        if (!Uri.TryCreate(release.HtmlUrl, UriKind.Absolute, out var releaseUri) ||
            !string.Equals(releaseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(releaseUri.IdnHost, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var releaseVersionDisplay = FormatVersion(releaseVersion);
        return new UpdateReleaseInfo(
            installedVersion,
            releaseVersion,
            FormatVersion(installedVersion),
            releaseVersionDisplay,
            string.IsNullOrWhiteSpace(release.Name) ? $"ModbusLab {releaseVersionDisplay}" : release.Name.Trim(),
            releaseUri,
            release.PublishedAt);
    }

    private sealed class GitHubReleaseResponse
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("published_at")]
        public DateTimeOffset? PublishedAt { get; set; }
    }
}

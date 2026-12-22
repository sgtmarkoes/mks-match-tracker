using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace MksMatchTracker.Core.Services;

/// <summary>
/// Where the app looks for new releases. Fill in the GitHub repository that hosts the releases.
/// Leave empty to disable the update check.
/// </summary>
public static class UpdateConfig
{
    public const string GitHubOwner = "sgtmarkoes";
    public const string GitHubRepo = "mks-match-tracker";

    public static bool IsConfigured =>
        !string.IsNullOrWhiteSpace(GitHubOwner) && !string.IsNullOrWhiteSpace(GitHubRepo);

    public static string LatestReleaseApiUrl =>
        $"https://api.github.com/repos/{GitHubOwner}/{GitHubRepo}/releases/latest";

    public static string ReleasesPageUrl =>
        $"https://github.com/{GitHubOwner}/{GitHubRepo}/releases";
}

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    Version? LatestVersion,
    string? DownloadUrl,
    string? ReleasePageUrl,
    string? Error)
{
    public static UpdateCheckResult None() => new(false, null, null, null, null);

    public static UpdateCheckResult Failed(string error) => new(false, null, null, null, error);
}

public static class UpdateChecker
{
    public const string UserAgent = "MksMatchTracker-UpdateCheck";

    public static Version Normalize(Version version)
    {
        return new Version(
            Math.Max(version.Major, 0),
            Math.Max(version.Minor, 0),
            Math.Max(version.Build, 0),
            Math.Max(version.Revision, 0));
    }

    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string value = text.Trim();
        if (value.StartsWith('v') || value.StartsWith('V'))
        {
            value = value[1..];
        }

        int suffix = value.IndexOfAny(new[] { '-', '+', ' ' });
        if (suffix >= 0)
        {
            value = value[..suffix];
        }

        if (!Version.TryParse(value, out Version? parsed))
        {
            return false;
        }

        version = Normalize(parsed);
        return true;
    }

    public static bool IsNewer(Version current, Version latest)
    {
        return Normalize(latest) > Normalize(current);
    }

    /// <summary>
    /// Parses the GitHub "latest release" JSON. Returns null when the payload is not a usable release.
    /// </summary>
    public static UpdateCheckResult ParseReleaseJson(string json, Version currentVersion)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return UpdateCheckResult.Failed("Unexpected response from GitHub.");
            }

            string? tag = GetString(root, "tag_name");
            if (!TryParseVersion(tag, out Version latest))
            {
                return UpdateCheckResult.Failed("The latest release has no usable version tag.");
            }

            string? releasePage = GetString(root, "html_url");
            if (!IsGitHubUrl(releasePage))
            {
                releasePage = null;
            }

            string? downloadUrl = null;
            if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
            {
                string? exeUrl = null;
                string? zipUrl = null;
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    if (asset.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string? name = GetString(asset, "name");
                    string? url = GetString(asset, "browser_download_url");
                    if (name is null || !IsGitHubUrl(url))
                    {
                        continue;
                    }

                    if (exeUrl is null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeUrl = url;
                    }
                    else if (zipUrl is null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zipUrl = url;
                    }
                }

                downloadUrl = exeUrl ?? zipUrl;
            }

            downloadUrl ??= releasePage;
            if (downloadUrl is null)
            {
                return UpdateCheckResult.Failed("The latest release has no download link.");
            }

            bool available = IsNewer(currentVersion, latest);
            return new UpdateCheckResult(available, latest, downloadUrl, releasePage, null);
        }
        catch (JsonException)
        {
            return UpdateCheckResult.Failed("Unexpected response from GitHub.");
        }
    }

    public static async Task<UpdateCheckResult> CheckAsync(
        Version currentVersion,
        string owner,
        string repo,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
        {
            return UpdateCheckResult.None();
        }

        string url = $"https://api.github.com/repos/{owner}/{repo}/releases/latest";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using HttpResponseMessage response = await httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return UpdateCheckResult.Failed($"GitHub returned {(int)response.StatusCode}.");
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseReleaseJson(json, currentVersion);
        }
        catch (OperationCanceledException)
        {
            return UpdateCheckResult.Failed("The update check timed out.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
        {
            return UpdateCheckResult.Failed("Could not reach GitHub.");
        }
    }

    public static bool IsGitHubUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) &&
               uri.Scheme == Uri.UriSchemeHttps &&
               (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }
}

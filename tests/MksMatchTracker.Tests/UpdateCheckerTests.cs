using System.Net;
using System.Net.Http;
using MksMatchTracker.Core.Services;
using Xunit;

namespace MksMatchTracker.Tests;

public sealed class UpdateCheckerTests
{
    private const string ReleaseJson = """
        {
          "tag_name": "v0.3.0",
          "html_url": "https://github.com/example/mks-match-tracker/releases/tag/v0.3.0",
          "assets": [
            {
              "name": "MksMatchTracker-win-x64.zip",
              "browser_download_url": "https://github.com/example/mks-match-tracker/releases/download/v0.3.0/MksMatchTracker-win-x64.zip"
            },
            {
              "name": "checksums.txt",
              "browser_download_url": "https://github.com/example/mks-match-tracker/releases/download/v0.3.0/checksums.txt"
            }
          ]
        }
        """;

    [Theory]
    [InlineData("v0.2.0", 0, 2, 0)]
    [InlineData("0.2.0", 0, 2, 0)]
    [InlineData("V1.10.3", 1, 10, 3)]
    [InlineData("v0.3.0-beta.1", 0, 3, 0)]
    public void TryParseVersion_Handles_Tags(string tag, int major, int minor, int build)
    {
        Assert.True(UpdateChecker.TryParseVersion(tag, out Version version));
        Assert.Equal(new Version(major, minor, build, 0), version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v")]
    [InlineData(null)]
    public void TryParseVersion_Rejects_Invalid_Tags(string? tag)
    {
        Assert.False(UpdateChecker.TryParseVersion(tag, out _));
    }

    [Fact]
    public void IsNewer_Compares_Normalized_Versions()
    {
        Assert.True(UpdateChecker.IsNewer(new Version(0, 2, 0, 0), new Version(0, 2, 1, 0)));
        Assert.True(UpdateChecker.IsNewer(new Version(0, 2, 0, 0), new Version(0, 3, 0, 0)));
        Assert.True(UpdateChecker.IsNewer(new Version(0, 2, 0, 0), new Version(1, 0, 0, 0)));
        Assert.False(UpdateChecker.IsNewer(new Version(0, 2, 0, 0), new Version(0, 2, 0, 0)));
        Assert.False(UpdateChecker.IsNewer(new Version(0, 2, 0, 0), new Version(0, 1, 9, 0)));
    }

    [Fact]
    public void ParseReleaseJson_Finds_Update_And_Zip_Asset()
    {
        UpdateCheckResult result = UpdateChecker.ParseReleaseJson(ReleaseJson, new Version(0, 2, 0, 0));

        Assert.True(result.UpdateAvailable);
        Assert.Equal(new Version(0, 3, 0, 0), result.LatestVersion);
        Assert.Equal(
            "https://github.com/example/mks-match-tracker/releases/download/v0.3.0/MksMatchTracker-win-x64.zip",
            result.DownloadUrl);
        Assert.Equal("https://github.com/example/mks-match-tracker/releases/tag/v0.3.0", result.ReleasePageUrl);
        Assert.Null(result.Error);
    }

    [Fact]
    public void ParseReleaseJson_Reports_No_Update_When_Same_Version()
    {
        UpdateCheckResult result = UpdateChecker.ParseReleaseJson(ReleaseJson, new Version(0, 3, 0, 0));

        Assert.False(result.UpdateAvailable);
        Assert.Null(result.Error);
    }

    [Fact]
    public void ParseReleaseJson_Prefers_Exe_Asset_Over_Zip()
    {
        const string json = """
            {
              "tag_name": "v0.4.0",
              "html_url": "https://github.com/example/mks-match-tracker/releases/tag/v0.4.0",
              "assets": [
                { "name": "MksMatchTracker-win-x64.zip", "browser_download_url": "https://github.com/example/mks-match-tracker/releases/download/v0.4.0/MksMatchTracker-win-x64.zip" },
                { "name": "MksMatchTracker.exe", "browser_download_url": "https://github.com/example/mks-match-tracker/releases/download/v0.4.0/MksMatchTracker.exe" }
              ]
            }
            """;

        UpdateCheckResult result = UpdateChecker.ParseReleaseJson(json, new Version(0, 3, 1, 0));

        Assert.True(result.UpdateAvailable);
        Assert.Equal("https://github.com/example/mks-match-tracker/releases/download/v0.4.0/MksMatchTracker.exe", result.DownloadUrl);
    }

    [Fact]
    public void ParseReleaseJson_Falls_Back_To_Release_Page_Without_Zip()
    {
        const string json = """
            {
              "tag_name": "v0.4.0",
              "html_url": "https://github.com/example/mks-match-tracker/releases/tag/v0.4.0",
              "assets": []
            }
            """;

        UpdateCheckResult result = UpdateChecker.ParseReleaseJson(json, new Version(0, 2, 0, 0));

        Assert.True(result.UpdateAvailable);
        Assert.Equal("https://github.com/example/mks-match-tracker/releases/tag/v0.4.0", result.DownloadUrl);
    }

    [Fact]
    public void ParseReleaseJson_Rejects_Non_GitHub_Download_Url()
    {
        const string json = """
            {
              "tag_name": "v0.4.0",
              "html_url": "https://evil.example.com/download",
              "assets": [
                { "name": "app.zip", "browser_download_url": "https://evil.example.com/app.zip" }
              ]
            }
            """;

        UpdateCheckResult result = UpdateChecker.ParseReleaseJson(json, new Version(0, 2, 0, 0));

        Assert.False(result.UpdateAvailable);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void ParseReleaseJson_Handles_Malformed_Json()
    {
        UpdateCheckResult result = UpdateChecker.ParseReleaseJson("{ not json", new Version(0, 2, 0, 0));

        Assert.False(result.UpdateAvailable);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task CheckAsync_Returns_Update_From_Http_Response()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, ReleaseJson);
        using var client = new HttpClient(handler);

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new Version(0, 2, 0, 0),
            "example",
            "mks-match-tracker",
            client);

        Assert.True(result.UpdateAvailable);
        Assert.Equal(new Version(0, 3, 0, 0), result.LatestVersion);
        Assert.Equal("https://api.github.com/repos/example/mks-match-tracker/releases/latest", handler.LastRequestUri?.ToString());
        Assert.Contains("MksMatchTracker-UpdateCheck", handler.LastUserAgent);
    }

    [Fact]
    public async Task CheckAsync_Reports_Error_On_Http_Failure()
    {
        using var handler = new StubHandler(HttpStatusCode.NotFound, "{}");
        using var client = new HttpClient(handler);

        UpdateCheckResult result = await UpdateChecker.CheckAsync(
            new Version(0, 2, 0, 0),
            "example",
            "mks-match-tracker",
            client);

        Assert.False(result.UpdateAvailable);
        Assert.Contains("404", result.Error);
    }

    [Fact]
    public async Task CheckAsync_Skips_When_Not_Configured()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, ReleaseJson);
        using var client = new HttpClient(handler);

        UpdateCheckResult result = await UpdateChecker.CheckAsync(new Version(0, 2, 0, 0), "", "", client);

        Assert.False(result.UpdateAvailable);
        Assert.Null(result.Error);
        Assert.Null(handler.LastRequestUri);
    }

    [Theory]
    [InlineData("https://github.com/example/repo/releases/download/v1/app.zip", true)]
    [InlineData("https://objects.githubusercontent.com/asset.zip", true)]
    [InlineData("http://github.com/example/repo", false)]
    [InlineData("https://evil.example.com/app.zip", false)]
    [InlineData("file:///C:/app.zip", false)]
    [InlineData(null, false)]
    public void IsGitHubUrl_Allows_Only_Https_GitHub_Hosts(string? url, bool expected)
    {
        Assert.Equal(expected, UpdateChecker.IsGitHubUrl(url));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public StubHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public Uri? LastRequestUri { get; private set; }
        public string LastUserAgent { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            LastUserAgent = request.Headers.UserAgent.ToString();
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body)
            });
        }
    }
}

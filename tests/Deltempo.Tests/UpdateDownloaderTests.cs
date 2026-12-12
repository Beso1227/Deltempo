using System.IO;
using System.Net;
using System.Net.Http;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using WinTempCleaner.Core.Update;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Exercises the update download engine through a stub handler. This path previously
/// had no tests at all, which let two breaks ship undetected: the final response was
/// disposed on loop exit before its body was read, and redirect validation rejected
/// real GitHub CDN redirect targets.
/// </summary>
public sealed class UpdateDownloaderTests : IDisposable
{
    private const string ArtifactUrl = "https://github.com/Beso1227/Deltempo/releases/download/v9.9.9/Deltempo.exe";
    private const string CdnUrl = "https://objects.githubusercontent.com/github-production-release-asset-2e65be/296%2Ftoken-blob?sig=fakesig";

    private readonly List<HttpClient> _clients = [];

    public void Dispose()
    {
        UpdateDownloader.ClientOverrideForTests = null;
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses;

        public StubHandler(params Func<HttpResponseMessage>[] responses)
        {
            _responses = new Queue<Func<HttpResponseMessage>>(responses);
        }

        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            var next = _responses.Count > 0
                ? _responses.Dequeue()()
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            return Task.FromResult(next);
        }
    }

    private static HttpResponseMessage Ok(string body) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };

    private static HttpResponseMessage Redirect(string? location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        if (location != null)
        {
            response.Headers.Location = new Uri(location);
        }

        return response;
    }

    private string InstallHandler(StubHandler handler)
    {
        var client = new HttpClient(handler);
        _clients.Add(client);
        UpdateDownloader.ClientOverrideForTests = client;
        return Path.Combine(Path.GetTempPath(), "deltempo-dl-tests-" + Guid.NewGuid().ToString("N"));
    }

    private static string Sha256Hex(string body) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

    [Fact]
    public async Task DirectOk_DownloadsBodyAndVerifiesHash()
    {
        string stagingDir = InstallHandler(new StubHandler(() => Ok("hello-body")));

        var (filePath, sha256, fileSize) = await UpdateDownloader.DownloadAsync(
            ArtifactUrl, stagingDir, "Deltempo.exe", Sha256Hex("hello-body"), expectedSize: 10, ct: TestContext.Current.CancellationToken);

        Assert.Equal("hello-body", await File.ReadAllTextAsync(filePath, TestContext.Current.CancellationToken));
        Assert.Equal(Sha256Hex("hello-body"), sha256);
        Assert.Equal(10, fileSize);
    }

    [Fact]
    public async Task RedirectThenOk_DownloadsBodyAfterRedirectHop()
    {
        // Regression: the redirect hop must be disposed, the final response must not be.
        string stagingDir = InstallHandler(new StubHandler(
            () => Redirect(CdnUrl),
            () => Ok("after-redirect")));

        var (filePath, _, _) = await UpdateDownloader.DownloadAsync(
            ArtifactUrl, stagingDir, "Deltempo.exe", Sha256Hex("after-redirect"), ct: TestContext.Current.CancellationToken);

        Assert.Equal("after-redirect", await File.ReadAllTextAsync(filePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RedirectMissingLocation_ThrowsSecurityException()
    {
        string stagingDir = InstallHandler(new StubHandler(() => Redirect(null)));

        await Assert.ThrowsAsync<SecurityException>(() =>
            UpdateDownloader.DownloadAsync(ArtifactUrl, stagingDir, "Deltempo.exe", ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RedirectToDisallowedHost_ThrowsSecurityException()
    {
        string stagingDir = InstallHandler(new StubHandler(() => Redirect("https://evil.example/payload.exe")));

        await Assert.ThrowsAsync<SecurityException>(() =>
            UpdateDownloader.DownloadAsync(ArtifactUrl, stagingDir, "Deltempo.exe", ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ShaMismatch_ThrowsAndDeletesStagedFile()
    {
        string stagingDir = InstallHandler(new StubHandler(() => Ok("tampered")));
        string stagedPath = Path.Combine(stagingDir, "Deltempo.exe");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UpdateDownloader.DownloadAsync(ArtifactUrl, stagingDir, "Deltempo.exe", Sha256Hex("original"), ct: TestContext.Current.CancellationToken));

        Assert.False(File.Exists(stagedPath));
    }

    [Fact]
    public async Task ContentLengthOverCap_ThrowsBeforeStreaming()
    {
        string stagingDir = InstallHandler(new StubHandler(() => Ok("0123456789")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UpdateDownloader.DownloadAsync(
                ArtifactUrl, stagingDir, "Deltempo.exe", ct: TestContext.Current.CancellationToken, maxDownloadSizeBytes: 4));
    }

    [Fact]
    public async Task TraversalFileName_IsReducedToBareNameInsideStagingDir()
    {
        string stagingDir = InstallHandler(new StubHandler(() => Ok("payload")));

        var (filePath, _, _) = await UpdateDownloader.DownloadAsync(
            ArtifactUrl, stagingDir, @"..\..\evil.exe", ct: TestContext.Current.CancellationToken);

        string fullStaging = Path.GetFullPath(stagingDir);
        Assert.StartsWith(fullStaging + Path.DirectorySeparatorChar, Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("evil.exe", Path.GetFileName(filePath));
        Assert.True(File.Exists(filePath));
    }
}

public class UpdateSecurityValidatorRedirectTests
{
    [Fact]
    public void RedirectToGitHubCdnTokenPath_IsAccepted()
    {
        var uri = new Uri("https://objects.githubusercontent.com/github-production-release-asset-2e65be/296%2Ftoken-blob?sig=fakesig");

        Assert.True(UpdateSecurityValidator.IsValidRedirectTarget(uri, out _));
    }

    [Fact]
    public void RedirectToDisallowedHost_IsRejected()
    {
        var uri = new Uri("https://evil.example/Beso1227/Deltempo/releases/download/v1/Deltempo.exe");

        Assert.False(UpdateSecurityValidator.IsValidRedirectTarget(uri, out string reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void RedirectOverHttp_IsRejected()
    {
        var uri = new Uri("http://objects.githubusercontent.com/github-production-release-asset-2e65be/token"); // DevSkim: ignore DS137138

        Assert.False(UpdateSecurityValidator.IsValidRedirectTarget(uri, out _));
    }

    [Fact]
    public void ManifestUrl_PassesManifestValidationButNotArtifactValidation()
    {
        const string manifestUrl = "https://github.com/Beso1227/Deltempo/releases/download/v9.9.9/update-manifest.json";

        Assert.True(UpdateSecurityValidator.IsValidManifestUrl(manifestUrl, out _));
        Assert.False(UpdateSecurityValidator.IsValidDownloadUrl(manifestUrl, out _));
    }

    [Fact]
    public void ManifestUrl_FromDisallowedHost_IsRejected()
    {
        const string manifestUrl = "https://evil.example/Beso1227/Deltempo/releases/download/v9.9.9/update-manifest.json";

        Assert.False(UpdateSecurityValidator.IsValidManifestUrl(manifestUrl, out _));
    }
}

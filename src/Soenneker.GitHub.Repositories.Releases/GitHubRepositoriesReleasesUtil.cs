using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Kiota.Abstractions;
using Soenneker.Extensions.Configuration;
using Soenneker.Extensions.Task;
using Soenneker.Extensions.ValueTask;
using Soenneker.GitHub.ClientUtil.Abstract;
using Soenneker.GitHub.OpenApiClient;
using Soenneker.GitHub.OpenApiClient.Repos.Item.Item.Releases;
using Soenneker.GitHub.OpenApiClient.Models;
using Soenneker.GitHub.Repositories.Releases.Abstract;
using Soenneker.GitHub.Repositories.Tags.Abstract;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Soenneker.GitHub.Client.Http.Abstract;
using Soenneker.Utils.File.Abstract;
using Soenneker.Extensions.String;

namespace Soenneker.GitHub.Repositories.Releases;

/// <inheritdoc cref="IGitHubRepositoriesReleasesUtil" />
public sealed class GitHubRepositoriesReleasesUtil : IGitHubRepositoriesReleasesUtil
{
    private readonly IGitHubOpenApiClientUtil _gitHubOpenApiClientUtil;
    private readonly IGitHubRepositoriesTagsUtil _tagsUtil;
    private readonly IConfiguration _configuration;
    private readonly IGitHubHttpClient _gitHubHttpClient;
    private readonly IFileUtil _fileUtil;
    private readonly ILogger<GitHubRepositoriesReleasesUtil> _logger;

    public GitHubRepositoriesReleasesUtil(ILogger<GitHubRepositoriesReleasesUtil> logger, IGitHubOpenApiClientUtil gitHubOpenApiClientUtil,
        IGitHubRepositoriesTagsUtil tagsUtil, IConfiguration configuration, IGitHubHttpClient gitHubHttpClient, IFileUtil fileUtil)
    {
        _logger = logger;
        _gitHubOpenApiClientUtil = gitHubOpenApiClientUtil;
        _tagsUtil = tagsUtil;
        _configuration = configuration;
        _gitHubHttpClient = gitHubHttpClient;
        _fileUtil = fileUtil;
    }

    public async ValueTask Create(string owner, string repo, string tagName, string releaseName, string releaseBody, string filePath, bool isDraft = false,
        bool isPrerelease = false, CancellationToken cancellationToken = default)
    {
        try
        {
            bool tagExists = await _tagsUtil.DoesTagExist(owner, repo, tagName, cancellationToken)
                                            .NoSync();

            if (!tagExists)
            {
                await _tagsUtil.Create(owner, repo, tagName, cancellationToken)
                               .NoSync();
                GitHubRepositoriesReleasesLog.CreatedTag(_logger, tagName, null);
            }
            else
            {
                GitHubRepositoriesReleasesLog.ExistingTag(_logger, tagName, null);
            }

            GitHubOpenApiClient client = await _gitHubOpenApiClientUtil.Get(cancellationToken)
                                                                       .NoSync();

            var releaseRequest = new ReposCreateReleaseRequest
            {
                TagName = tagName,
                Name = releaseName,
                Body = releaseBody,
                Draft = isDraft,
                Prerelease = isPrerelease
            };

            Release? release = await client.Repos[owner][repo]
                                           .Releases.PostAsync(releaseRequest, cancellationToken: cancellationToken)
                                           .NoSync();

            if (release?.Id == null)
                throw new InvalidOperationException("GitHub did not return the created release or its ID.");

            GitHubRepositoriesReleasesLog.CreatedRelease(_logger, release.Name, null);

            await UploadAsset(owner, repo, release.Id.Value, filePath, cancellationToken)
                .NoSync();
            GitHubRepositoriesReleasesLog.UploadedFile(_logger, Path.GetFileName(filePath), null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unexpected error occurred: {Message}", ex.Message);
            throw;
        }
    }

    public async ValueTask UploadAsset(string owner, string repo, long releaseId, string filePath, CancellationToken cancellationToken = default)
    {
        var uploadUrl = $"https://uploads.github.com/repos/{owner}/{repo}/releases/{releaseId}/assets?name={Uri.EscapeDataString(Path.GetFileName(filePath))}";

        if (!await _fileUtil.Exists(filePath, cancellationToken))
        {
            _logger.LogError("UploadAsset: File not found at path '{FilePath}'", filePath);
            throw new FileNotFoundException("Upload file not found.", filePath);
        }

        GitHubRepositoriesReleasesLog.Upload(_logger, Path.GetFileName(filePath), null);

        cancellationToken.ThrowIfCancellationRequested();
        await using FileStream fileStream = _fileUtil.OpenRead(filePath);
        using var content = new StreamContent(fileStream);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using var request = new HttpRequestMessage(HttpMethod.Post, uploadUrl);
        request.Content = content;

        var token = _configuration.GetStringStrict("GH:TOKEN");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.ParseAdd(Guid.NewGuid()
                                               .ToString());

        HttpClient httpClient = await _gitHubHttpClient.GetForUpload(cancellationToken)
                                                       .NoSync();

        using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("UploadAsset: Upload failed. Status: {StatusCode}, Reason: {ReasonPhrase}, Body: {Body}", response.StatusCode,
                response.ReasonPhrase, responseBody);
            response.EnsureSuccessStatusCode();
        }

        GitHubRepositoriesReleasesLog.Uploaded(_logger, Path.GetFileName(filePath), null);
    }

    public async ValueTask Delete(string owner, string repo, string tagName, bool deleteTag = true, CancellationToken cancellationToken = default)
    {
        try
        {
            GitHubOpenApiClient client = await _gitHubOpenApiClientUtil.Get(cancellationToken)
                                                                       .NoSync();
            Release? release = await Get(owner, repo, tagName, cancellationToken)
                .NoSync();

            if (release == null)
                return;

            if (release.Id is not long releaseId)
                throw new InvalidOperationException($"GitHub did not return an ID for release '{tagName}'.");

            await client.Repos[owner][repo]
                        .Releases[releaseId]
                        .DeleteAsync(cancellationToken: cancellationToken)
                        .NoSync();
            GitHubRepositoriesReleasesLog.DeleteRelease(_logger, tagName, null);

            if (deleteTag)
            {
                bool tagExists = await _tagsUtil.DoesTagExist(owner, repo, tagName, cancellationToken)
                                                .NoSync();
                if (tagExists)
                {
                    await _tagsUtil.Delete(owner, repo, tagName, cancellationToken)
                                   .NoSync();
                    GitHubRepositoriesReleasesLog.DeletedTag(_logger, tagName, null);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while deleting release: {Message}", ex.Message);
            throw;
        }
    }

    public async ValueTask DeleteAllForRepository(string owner, string repo, bool deleteTags = true, CancellationToken cancellationToken = default)
    {
        try
        {
            IReadOnlyList<Release> releases = await GetAll(owner, repo, cancellationToken)
                .NoSync();

            foreach (Release release in releases)
            {
                if (release.TagName.IsNullOrWhiteSpace())
                    continue;

                await Delete(owner, repo, release.TagName, deleteTags, cancellationToken)
                    .NoSync();
            }

            GitHubRepositoriesReleasesLog.DeletedReleases(_logger, releases.Count, repo, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while deleting all releases for repository '{Repo}': {Message}", repo, ex.Message);
            throw;
        }
    }

    public async ValueTask<List<string>> DownloadAllLatestReleaseAssets(string owner, string repo, string downloadDirectory,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Release? release = await GetLatestNonDraftRelease(owner, repo, cancellationToken);
            if (release?.Assets == null || release.Assets.Count == 0)
            {
                _logger.LogWarning("Latest release has no assets.");
                return [];
            }

            var downloadedPaths = new List<string>(release.Assets.Count);
            foreach (ReleaseAsset asset in release.Assets)
            {
                string? path = await DownloadAsset(asset, downloadDirectory, cancellationToken);
                if (path != null)
                    downloadedPaths.Add(path);
            }

            return downloadedPaths;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error downloading all release assets.");
            throw;
        }
    }

    public async ValueTask<string?> DownloadReleaseAssetByNamePattern(string owner, string repo, string downloadDirectory, IEnumerable<string> nameContains,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Release? release = await GetLatestNonDraftRelease(owner, repo, cancellationToken);
            if (release?.Assets == null)
            {
                _logger.LogWarning("No assets found.");
                return null;
            }

            ReleaseAsset? asset = null;
            foreach (ReleaseAsset candidate in release.Assets)
            {
                if (candidate.Name is null)
                    continue;

                bool matches = true;
                foreach (string part in nameContains)
                {
                    if (candidate.Name.Contains(part, StringComparison.OrdinalIgnoreCase))
                        continue;
                    matches = false;
                    break;
                }

                if (!matches)
                    continue;

                asset = candidate;
                break;
            }

            if (asset == null)
            {
                _logger.LogWarning("No matching asset found in release {Tag}", release.TagName);
                return null;
            }

            return await DownloadAsset(asset, downloadDirectory, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in DownloadReleaseAssetByNamePattern");
            throw;
        }
    }

    public async ValueTask<Release?> Get(string owner, string repo, string tagName, CancellationToken cancellationToken = default)
    {
        Release? release = await FindRelease(owner, repo, tagName, latest: false, cancellationToken).NoSync();
        if (release == null)
        {
            _logger.LogWarning("No release for tag '{TagName}'", tagName);
            return null;
        }

        GitHubRepositoriesReleasesLog.Found(_logger, release.Name, tagName, null);
        return release;
    }

    public async ValueTask<IReadOnlyList<Release>> GetAll(string owner, string repo, CancellationToken cancellationToken = default)
    {
        GitHubOpenApiClient client = await _gitHubOpenApiClientUtil.Get(cancellationToken)
                                                                   .NoSync();

        List<Release>? releases = null;
        var page = 1;
        const int perPage = 100;

        var endpoint = client.Repos[owner][repo].Releases;
        Action<RequestConfiguration<ReleasesRequestBuilder.ReleasesRequestBuilderGetQueryParameters>> configurePage = config =>
        {
            config.QueryParameters.Page = page;
            config.QueryParameters.PerPage = perPage;
        };

        while (true)
        {
            List<Release>? pageOfReleases = await endpoint.GetAsync(configurePage, cancellationToken).NoSync();

            if (pageOfReleases == null || pageOfReleases.Count == 0)
                break;

            if (releases == null) releases = pageOfReleases;
            else releases.AddRange(pageOfReleases);

            if (pageOfReleases.Count < perPage)
                break;

            page++;
        }

        GitHubRepositoriesReleasesLog.Retrieved(_logger, releases?.Count ?? 0, repo, null);
        return releases ?? [];
    }

    private ValueTask<Release?> GetLatestNonDraftRelease(string owner, string repo, CancellationToken cancellationToken) =>
        FindRelease(owner, repo, null, latest: true, cancellationToken);

    private async ValueTask<Release?> FindRelease(string owner, string repo, string? tagName, bool latest, CancellationToken cancellationToken)
    {
        GitHubOpenApiClient client = await _gitHubOpenApiClientUtil.Get(cancellationToken).NoSync();
        var endpoint = client.Repos[owner][repo].Releases;
        Release? best = null;
        var page = 1;
        const int perPage = 100;
        Action<RequestConfiguration<ReleasesRequestBuilder.ReleasesRequestBuilderGetQueryParameters>> configurePage = config =>
        {
            config.QueryParameters.Page = page;
            config.QueryParameters.PerPage = perPage;
        };

        while (true)
        {
            List<Release>? releases = await endpoint.GetAsync(configurePage, cancellationToken).NoSync();
            if (releases is null)
                return best;

            foreach (Release candidate in releases)
            {
                if (!latest)
                {
                    if (candidate.TagName == tagName)
                        return candidate;
                }
                else if (!candidate.Draft.GetValueOrDefault() && (best is null || Nullable.Compare(candidate.CreatedAt, best.CreatedAt) > 0))
                    best = candidate;
            }

            if (releases.Count < perPage)
                return best;

            page++;
        }
    }

    private async ValueTask<string?> DownloadAsset(ReleaseAsset asset, string downloadDirectory, CancellationToken cancellationToken = default)
    {
        if (asset.Name == null || asset.BrowserDownloadUrl == null)
            throw new InvalidOperationException("GitHub returned a release asset without a name or download URL.");

        string filePath = Path.Combine(downloadDirectory, asset.Name);
        string downloadUrl = asset.BrowserDownloadUrl;

        HttpClient httpClient = await _gitHubHttpClient.Get(cancellationToken)
                                                       .NoSync();

        var token = _configuration.GetStringStrict("GH:TOKEN");
        using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.ParseAdd(Guid.NewGuid().ToString());

        GitHubRepositoriesReleasesLog.Download(_logger, asset.Name, downloadUrl, null);

        using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Download failed for {Name}. Status: {StatusCode}, Body: {Body}", asset.Name, response.StatusCode, body);
            return null;
        }

        await using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        await response.Content.CopyToAsync(fs, cancellationToken);

        GitHubRepositoriesReleasesLog.Saved(_logger, filePath, null);
        return filePath;
    }
}

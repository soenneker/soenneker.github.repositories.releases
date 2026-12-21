using Microsoft.Extensions.Logging;
using System;

namespace Soenneker.GitHub.Repositories.Releases;

internal static class GitHubRepositoriesReleasesLog
{
    internal static readonly Action<ILogger, string?, Exception?> CreatedTag =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Tag '{TagName}' created successfully.");

    internal static readonly Action<ILogger, string?, Exception?> ExistingTag =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Tag '{TagName}' already exists. Skipping tag creation.");

    internal static readonly Action<ILogger, string?, Exception?> CreatedRelease =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Release '{ReleaseName}' created successfully.");

    internal static readonly Action<ILogger, string?, Exception?> UploadedFile =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Executable '{FileName}' uploaded successfully.");

    internal static readonly Action<ILogger, string?, Exception?> Upload =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "UploadAsset: Starting upload for file '{FileName}'");

    internal static readonly Action<ILogger, string?, Exception?> Uploaded =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "UploadAsset: Upload successful for '{FileName}'");

    internal static readonly Action<ILogger, string?, Exception?> DeleteRelease =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Release with tag '{TagName}' deleted.");

    internal static readonly Action<ILogger, string?, Exception?> DeletedTag =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Tag '{TagName}' deleted.");

    internal static readonly Action<ILogger, int, string?, Exception?> DeletedReleases =
        LoggerMessage.Define<int, string?>(LogLevel.Information, default, "Deleted {Count} releases for repository '{Repo}'");

    internal static readonly Action<ILogger, string?, string?, Exception?> Found =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Found release '{ReleaseName}' with tag '{TagName}'");

    internal static readonly Action<ILogger, int, string?, Exception?> Retrieved =
        LoggerMessage.Define<int, string?>(LogLevel.Information, default, "Retrieved {Count} releases for '{Repo}'");

    internal static readonly Action<ILogger, string?, string?, Exception?> Download =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Downloading asset '{Name}' from {Url}");

    internal static readonly Action<ILogger, string?, Exception?> Saved =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Saved asset to {Path}");
}

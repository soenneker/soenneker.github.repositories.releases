using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using System.Linq;
using System.Text.Json;

namespace Soenneker.GitHub.Repositories.Releases.Tests;

public sealed class RequestTests
{
    [Test]
    public async Task Lookup_stops_at_the_first_exact_match(CancellationToken cancellationToken)
    {
        string first = JsonSerializer.Serialize(Enumerable.Range(1, 100).Select(n => new { tag_name = $"v{n}" }));
        string last = """[{"tag_name":"v101"}]""";
        using var client = new LocalGitHubClient(uri => uri.Query.Contains("page=2", StringComparison.Ordinal) ? last : first);
        var util = new GitHubRepositoriesReleasesUtil(NullLogger<GitHubRepositoriesReleasesUtil>.Instance, client, null!, null!, null!, null!);

        foreach (var (tag, expected, calls) in new[] { ("v1", true, 1), ("v101", true, 2), ("V1", false, 2) })
        {
            int before = client.Calls;
            bool found = (await util.Get("owner", "repo", tag, cancellationToken))?.TagName == tag;
            if (found != expected || client.Calls - before != calls)
                throw new InvalidOperationException($"Unexpected lookup result or page count for {tag}.");
        }

        var all = await util.GetAll("owner", "repo", cancellationToken);
        if (all.Count != 101)
            throw new InvalidOperationException("Listing must still include every page.");
    }
}

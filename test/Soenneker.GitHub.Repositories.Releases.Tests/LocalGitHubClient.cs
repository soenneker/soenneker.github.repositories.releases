using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Soenneker.GitHub.ClientUtil.Abstract;
using Soenneker.GitHub.OpenApiClient;

namespace Soenneker.GitHub.Repositories.Releases.Tests;

internal sealed class LocalGitHubClient : HttpMessageHandler, IGitHubOpenApiClientUtil
{
    private readonly HttpClient _http;
    private readonly HttpClientRequestAdapter _adapter;
    private readonly GitHubOpenApiClient _client;
    private readonly Func<Uri, string> _respond;

    internal int Calls { get; private set; }

    internal LocalGitHubClient(Func<Uri, string> respond)
    {
        _respond = respond;
        _http = new HttpClient(this, disposeHandler: false);
        _adapter = new HttpClientRequestAdapter(new AnonymousAuthenticationProvider(), httpClient: _http) { BaseUrl = "https://example.invalid" };
        _client = new GitHubOpenApiClient(_adapter);
    }

    public ValueTask<GitHubOpenApiClient> Get(CancellationToken cancellationToken = default) => new(_client);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (request.Method != HttpMethod.Get || Calls > 10)
            throw new InvalidOperationException("Unexpected request.");

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_respond(request.RequestUri!), Encoding.UTF8, "application/json")
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _adapter.Dispose();
            _http.Dispose();
        }

        base.Dispose(disposing);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}

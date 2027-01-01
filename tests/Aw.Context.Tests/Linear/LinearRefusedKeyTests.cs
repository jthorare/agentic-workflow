using System.Net;
using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Linear;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Linear;

/// <summary>A key Linear refuses is reported to the host (#5742), which drops the secrets it remembers.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearRefusedKeyTests : IDisposable
{
    private static readonly LinearSettings _settings = LinearSettings.Create("http://127.0.0.1:7777/graphql", "env:READ", ["ENG"], "env:WRITE").Value;
    private readonly Host _host = new();
    private readonly Answer _linear = new();
    private readonly HttpClient _http;

    public LinearRefusedKeyTests()
    {
        _http = new HttpClient(_linear);
    }

    public void Dispose()
    {
        _http.Dispose();
        _linear.Dispose();
    }

    private LinearSourceParts Parts() => new(_http, static _ => "fixture-key", new FakeTimeProvider(), new CapturingLogger<LinearClient>()) { Credential = _host };

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, 1)]
    [InlineData(HttpStatusCode.BadGateway, 0)]
    public async Task The_read_client_reports_a_refused_key_and_nothing_else(HttpStatusCode status, int reported)
    {
        _linear.Status = status;

        var read = await new LinearClient(_settings, Parts()).Query<LinearIssueData>("Issue", new JsonObject { ["id"] = "ENG-1" }, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(read.IsError);
        Assert.Equal(reported, _host.Refusals);
    }

    [Fact]
    public async Task The_write_client_reports_a_refused_key()
    {
        _linear.Status = HttpStatusCode.Unauthorized;

        var written = await new LinearWriteClient(Parts()).UpdateComment(_settings, ExternalId.From("11111111-1111-4111-8111-111111111111"), "text", TestContext.Current.CancellationToken);

        Assert.Equal(LinearHubErrors.WriteKeyRefused.Code, written.Error.Code);
        Assert.Equal(1, _host.Refusals);
    }

    private sealed class Host : ILinearReadCredential
    {
        public int Refusals { get; private set; }

        public string? TokenFor(string? profilePointer) => "fixture-key";

        public void KeyRefused() => Refusals++;
    }

    private sealed class Answer : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent("{}") });
    }
}

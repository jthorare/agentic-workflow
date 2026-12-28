using System.Net;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Credentials;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Redaction;

namespace Aw.Forge.Tests.Contract;

/// <summary>
/// The real GitHub answers a second read of an open pull request with 304s, which it doesn't count (#7044). It only reads.
/// Skipped unless AW_FORGE_GITHUB_REPO (owner/name, with an open pull request) and AW_FORGE_TOKEN are both set.
/// </summary>
[Trait("Lane", "heavy")]
public sealed class GitHubKeptAnswersLiveTests
{
    [Fact]
    public async Task A_second_read_of_an_open_pull_request_costs_nothing()
    {
        var repo = Environment.GetEnvironmentVariable("AW_FORGE_GITHUB_REPO");
        if (repo?.Split('/') is not [var owner, var name] || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AW_FORGE_TOKEN")))
        {
            Assert.Skip("set AW_FORGE_GITHUB_REPO (owner/name) and AW_FORGE_TOKEN to read the real GitHub twice");
            return;
        }

        var cancellation = TestContext.Current.CancellationToken;
        var credentials = new EnvCredentialSource("github.com", "AW_FORGE_TOKEN", Environment.GetEnvironmentVariable);
        using var statuses = new Recorder();
        using var http = new HttpClient(statuses);
        var forge = new GitHubForge(new GitHubApi(http, credentials, new ForgeHosts(["github.com"])), credentials, new GitPusher(Redactor.Default), Redactor.Default);
        var heads = await forge.ListOpenHeads(new ForgeRepo("github.com", owner, name), cancellation);
        Assert.SkipWhen(heads.Value.Count == 0, "the repository has no open pull request");
        var pull = heads.Value[0].Ref;

        var first = await forge.GetPull(pull, cancellation);
        _ = await forge.Files(pull, cancellation);
        var asked = statuses.Seen.Count;
        var second = await forge.GetPull(pull, cancellation);
        _ = await forge.Files(pull, cancellation);

        Assert.Equal((first.Value.Title, first.Value.Head.Sha), (second.Value.Title, second.Value.Head.Sha));
        Assert.True(asked > 1);
        Assert.All(statuses.Seen.Skip(asked), static status => Assert.Equal(HttpStatusCode.NotModified, status));
    }

    private sealed class Recorder() : DelegatingHandler(new SocketsHttpHandler())
    {
        internal List<HttpStatusCode> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            Seen.Add(response.StatusCode);
            return response;
        }
    }
}

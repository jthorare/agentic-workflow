using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Credentials;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Kernel;
using Aw.Redaction;

namespace Aw.Forge.Tests.GitHub;

/// <summary>A GitHubForge over a scripted handler for the 403 tests (#5289): github.com allowed, one fixed credential.</summary>
internal static class ForbiddenForge
{
    /// <summary>The credential every request carries; no error may hold it.</summary>
    internal const string Secret = "sekret-value-0001";

    internal static GitHubForge Build(StubHandler http)
    {
        var credentials = new FixedCredentials();
        return new GitHubForge(new GitHubApi(new HttpClient(http), credentials, new ForgeHosts(["github.com"])), credentials, new GitPusher(Redactor.Default), Redactor.Default);
    }

    private sealed class FixedCredentials : ICredentialSource
    {
        public ValueTask<Result<string>> Token(string host, bool refresh, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Secret));
    }
}

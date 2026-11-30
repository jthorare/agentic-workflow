using System.Globalization;
using System.Text.Json;
using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Kernel;

namespace Aw.Connectors.Infrastructure.GitHub;

/// <summary>The single pull request read and its changed paths.</summary>
internal sealed partial class GitHubClient
{
    /// <inheritdoc />
    public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, CancellationToken cancellationToken) => PullRequest(repo, number, knownHead: null, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, string? knownHead, CancellationToken cancellationToken)
    {
        var root = await Prepare(repo, cancellationToken).ConfigureAwait(false);
        if (root.IsError)
        {
            return root.Error;
        }

        var pull = new Uri(string.Create(CultureInfo.InvariantCulture, $"{Base(root.Value)}/repos/{repo}/pulls/{number}"));
        var head = await Fetch(pull, cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        if (head.Value.RateLimitedUntil is { } limited)
        {
            return new GitHubPullDetailRead(Detail: null, limited);
        }

        if (head.Value.Body is not { ValueKind: JsonValueKind.Object } detail)
        {
            return ConnectorsErrors.BadReply.With("GitHub's pull request was not a JSON object.");
        }

        var withoutPaths = GitHubWire.ReadPull(detail, []);
        if (knownHead is { Length: > 0 } && string.Equals(withoutPaths.HeadSha, knownHead, StringComparison.Ordinal))
        {
            return new GitHubPullDetailRead(withoutPaths, RateLimitedUntil: null);   // paths change only with the head: the caller keeps the ones it has
        }

        var paths = await ReadPaths(pull, cancellationToken).ConfigureAwait(false);
        return paths.IsError
            ? paths.Error
            : paths.Value.RateLimitedUntil is { } until
                ? new GitHubPullDetailRead(Detail: null, until)
                : new GitHubPullDetailRead(GitHubWire.ReadPull(detail, paths.Value.Paths), RateLimitedUntil: null);
    }

    private async ValueTask<Result<(List<string> Paths, DateTimeOffset? RateLimitedUntil)>> ReadPaths(Uri pull, CancellationToken cancellationToken)
    {
        List<string> paths = [];
        Uri? files = new(pull.AbsoluteUri + "/files?per_page=100");
        for (var page = 0; files is not null && page < MaxFilePages; page++)
        {
            var step = await Fetch(files, cancellationToken).ConfigureAwait(false);
            if (step.IsError)
            {
                return step.Error;
            }

            if (step.Value.RateLimitedUntil is { } until)
            {
                return (paths, until);
            }

            if (step.Value.Body is not { ValueKind: JsonValueKind.Array } array)
            {
                return ConnectorsErrors.BadReply.With("GitHub's file list was not a JSON array.");
            }

            paths.AddRange(array.EnumerateArray().Select(GitHubWire.ReadPath).OfType<string>());
            files = step.Value.Next;
        }

        return (paths, null);
    }
}

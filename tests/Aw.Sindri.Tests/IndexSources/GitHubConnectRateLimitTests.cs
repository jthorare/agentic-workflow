using System.Text.Json;
using Aw.Connectors.Core.GitHub;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Host.IndexSources;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.IndexSources;

/// <summary>
/// #5316: `sindri index connect github` reads each listed repo once before it saves. A read GitHub rate limited comes back as a success with
/// RateLimitedUntil set and no issues: it checked nothing, so the command stops with the rate-limit code (AW-CONNECTORS-009) and saves nothing.
/// </summary>
public sealed class GitHubConnectRateLimitTests
{
    private const string Planted = "planted-secret-0123456789";
    private static readonly DateTimeOffset _until = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeSecretPrompts _prompts = new();
    private readonly FakeSecretWriter _secrets = new();
    private readonly InMemoryProfiles _profiles = new();
    private readonly RecordingProfileWriter _written = new();
    private readonly RateLimitedReader _reader = new();

    public GitHubConnectRateLimitTests()
    {
        var context = JsonDocument.Parse("""{"sources":{"github":{"repos":["acme/widgets","acme/gadgets"]}}}""").RootElement.Clone();
        var profile = new SindriProfile(1, "thor", Context: context);
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _prompts.Answer(Planted);
    }

    private GitHubConnect Connect() => new(_prompts, _profiles, _secrets, _secrets, _written, (_, _, _) => _reader, TimeProvider.System);

    [Fact, Trait("Lane", "unit")]
    public async Task A_rate_limited_check_of_the_first_repo_stops_the_command_and_saves_nothing()
    {
        _reader.Limited["acme/widgets"] = _until;

        var result = await Connect().Run(Ct);

        Assert.True(result.IsError);
        Assert.Equal("AW-CONNECTORS-009", result.Error.Code);
        Assert.Equal(ErrorKind.RateLimited, result.Error.Kind);
        Assert.Contains("rate limit", result.Error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nothing was saved", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Planted, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(["acme/widgets"], _reader.Checked);
        Assert.Empty(_secrets.Stored);
        Assert.Empty(_written.Pointers);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rate_limited_check_of_the_second_repo_stops_the_command_and_saves_nothing()
    {
        _reader.Limited["acme/gadgets"] = _until;

        var result = await Connect().Run(Ct);

        Assert.True(result.IsError);
        Assert.Equal("AW-CONNECTORS-009", result.Error.Code);
        Assert.Contains("acme/gadgets", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(["acme/widgets", "acme/gadgets"], _reader.Checked);
        Assert.Empty(_secrets.Stored);
        Assert.Empty(_written.Pointers);
    }

    private sealed class RecordingProfileWriter : ISourceTokenProfileWriter
    {
        public List<string> Pointers { get; } = [];

        public Result<bool> SetTeams(string source, IReadOnlyList<string> teams) => throw new NotSupportedException();

        public Result<bool> SetToken(string source, string pointer)
        {
            Pointers.Add(pointer);
            return true;
        }
    }

    // Answers a listed repo's read as GitHubClient does under a rate limit: a success, no issues, the cursor unmoved, RateLimitedUntil set.
    private sealed class RateLimitedReader : IGitHubReader
    {
        public List<string> Checked { get; } = [];

        public Dictionary<string, DateTimeOffset> Limited { get; } = new(StringComparer.Ordinal);

        public ValueTask<Result<GitHubPullPage>> Issues(string repo, GitHubCursor after, int limit, DateTimeOffset? before, CancellationToken cancellationToken)
        {
            Checked.Add(repo);
            return ValueTask.FromResult<Result<GitHubPullPage>>(new GitHubPullPage([], after, Limited.TryGetValue(repo, out var until) ? until : null));
        }

        public ValueTask<Result<GitHubCommentPage>> Comments(string repo, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubCommentPage>> IssueComments(string repo, int number, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, string? knownHead, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubReviewRead>> PullReviews(string repo, int number, string head, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

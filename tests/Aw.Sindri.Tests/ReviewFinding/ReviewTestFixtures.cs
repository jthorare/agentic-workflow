using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.ReviewFinding;

/// <summary>Shared pull-request test fixtures reused by review posting and submission tests.</summary>
internal static class ReviewTestFixtures
{
    internal static readonly string DefaultHead = new('a', 40);

    internal static CallerContext Caller(IIdGenerator ids, CallerClass who, string actor = "human:http") =>
        new(who, Terminal: false, actor, ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null);

    internal static ReviewPull Pull(string? head = null) =>
        new("acme/api", 1, "Add retry budget", "someone-else", Draft: false, new DateTimeOffset(2025, 12, 29, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero), head ?? DefaultHead, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");

    internal sealed class SyncedRepos(params string[] slugs) : IReviewRepos
    {
        private readonly string[] _synced = slugs.Length > 0 ? slugs : ["acme/api"];

        public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }
}

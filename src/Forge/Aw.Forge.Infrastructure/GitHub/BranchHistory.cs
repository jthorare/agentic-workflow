using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The GraphQL query for a branch's newest commits and their checks, and the reading of its reply.</summary>
internal static class BranchHistory
{
    // One page of checks a commit (100): a commit with more is marked truncated, never read as complete.
    private const string Query =
        "query($o:String!,$r:String!,$b:String!,$n:Int!){repository(owner:$o,name:$r){ref(qualifiedName:$b){target{... on Commit{history(first:$n){nodes{oid statusCheckRollup{contexts(first:100){pageInfo{hasNextPage} nodes{__typename ... on CheckRun{name status conclusion completedAt checkSuite{app{slug}}} ... on StatusContext{context state createdAt}}}}}}}}}}}";

    internal static byte[] Body(ForgeRepo repo, string branch) => J.Object(w =>
    {
        w.WriteString("query", Query);
        w.WriteStartObject("variables");
        w.WriteString("o", repo.Owner);
        w.WriteString("r", repo.Name);
        w.WriteString("b", "refs/heads/" + branch);
        w.WriteNumber("n", ForgeLimits.RecentCommits);
        w.WriteEndObject();
    });

    internal static Result<IReadOnlyList<CommitChecks>> Read(JsonElement body, string branch)
    {
        if (body.At("errors") is not null || body.At("data", "repository") is not { } repository)
        {
            return ForgeErrors.Rejected.With($"the commits of '{branch}' could not be read");
        }

        if (repository.At("ref") is not { } reference)
        {
            return ForgeErrors.NotFound.With($"no branch '{branch}'");
        }

        return reference.At("target", "history")?.At("nodes") is { } nodes
            ? Results.Success<IReadOnlyList<CommitChecks>>([.. nodes.Items().Select(Commit)])
            : ForgeErrors.Rejected.With($"the reply held no history for '{branch}'");
    }

    private static CommitChecks Commit(JsonElement node)
    {
        var sha = node.Str("oid");
        var contexts = node.At("statusCheckRollup", "contexts") ?? default;
        return new CommitChecks(
            sha,
            [.. (contexts.At("nodes") ?? default).Items().Select(c => Check(c, sha))],
            contexts.At("pageInfo")?.Flag("hasNextPage") ?? false);
    }

    private static CheckRun Check(JsonElement context, string sha)
    {
        if (context.Str("__typename") == "StatusContext")
        {
            var state = Lower(context.Str("state"));
            var conclusion = state switch { "error" => "failure", "expected" => "pending", _ => state };
            return new CheckRun(context.Str("context"), App: null, conclusion, sha, conclusion == "pending" ? null : context.Time("createdAt"));
        }

        var app = context.At("checkSuite", "app")?.Str("slug");
        var done = context.Str("status") == "COMPLETED";
        return new CheckRun(context.Str("name"), app, done ? Lower(context.Str("conclusion")) : "pending", sha, done ? context.Time("completedAt") : null);
    }

#pragma warning disable CA1308 // the port's conclusions are lowercase, as GitHub's REST replies spell them
    private static string Lower(string value) => value.ToLowerInvariant();
#pragma warning restore CA1308
}

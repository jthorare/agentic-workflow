using Aw.Sindri.Features.Missions;

namespace Aw.Sindri.Tests.Missions;

/// <summary>A packet written by hand: the three plan files and the stage cards, nothing a skill generates.</summary>
internal static class MissionPacketFixture
{
    internal static readonly string[] RepoFiles = ["src/a.cs", "src/b.cs", "src/Usage.cs"];

    internal const string Criteria = """[{"metric":"Steps by hand","baseline":"3","target":"1","kind":"objective"},""" + Audit + "]";

    /// <summary>The three parts of the post-ship audit.</summary>
    internal const string Audit = """{"metric":"Live delivery","baseline":"not proven","target":"works live","kind":"objective","audit":"liveDelivery"},{"metric":"Sprawl","baseline":"not swept","target":"0 findings","kind":"objective","audit":"sprawl"},{"metric":"Perf","baseline":"before","target":"after","kind":"objective","audit":"performance"}""";

    internal static string Task(string id, string deps, string writes, string? proof = """{"objective":["dotnet test --project tests/Aw.Sindri.Tests"]}""")
    {
        var proofField = proof is null ? "" : $",\"proofOfCompletion\":{proof}";
        return $$"""{"id":"{{id}}","workstream":"W1","title":"Stage {{id}}","deps":[{{deps}}],"size":"S","writeScope":[{{writes}}],"readSeeds":[],"acceptance":[{"id":"E1","text":"Given the repo, when the stage runs, then it works","evidence":["a test"]}],"budget":{"tokens":1000,"wallMinutes":30}{{proofField}}}""";
    }

    internal static ImportMissionRequest Request(string first, string second, string[]? shared = null, string mergeSuggest = "me", string? criteria = Criteria) => new(
        "owner/repo",
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["plan/tasks.json"] = $$"""{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Work"}],"tasks":[{{first}},{{second}}]}""",
            ["plan/mission.json"] = $$"""{"schemaVersion":1,"goal":"Two stages","mergeSuggest":{"S1":"{{mergeSuggest}}"},"cards":{"S1":"prs/pr-01.md","S2":"prs/pr-02.md"}{{(criteria is null ? "" : $",\"proofCriteria\":{criteria}")}} }""",
            ["plan/decisions.json"] = """{"schemaVersion":1,"decisions":[{"id":"D1","text":"Keep it small"}]}""",
            ["prs/pr-01.md"] = "# Stage 1",
            ["prs/pr-02.md"] = "# Stage 2",
        },
        RepoFiles,
        shared ?? []);
}

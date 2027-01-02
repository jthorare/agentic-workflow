#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Made-up answers of Sindri about a board where a lot goes on.</summary>
internal static class BusyBoard
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress","In Review","Done"],"repo":"acme/shop","autoMove":true}""";

    private const string Steps = """[{"id":"plan","title":"Plan the change","status":"succeeded"},{"id":"build","title":"Write the retry","status":"waiting"},{"id":"review","title":"Review","status":"pending"},{"id":"ci","title":"Wait for the checks","status":"pending"}]""";

    private const string First = $$$"""{"card":{"id":"card_1","column":"In Progress","title":"Retry the order export when the bucket is slow","issueKey":"AW-412","primaryPr":"acme/shop#88","version":4,"priority":"High","due":"2027-01-15","labels":"export, reliability","notes":"Keep the old bucket as the fallback.","autoMove":{"reason":"moved-by-person","text":"A person moved this card, so Auto-move leaves it here."}},"pr":{"pr":"acme/shop#88","title":"Retry the export three times","author":"dev","url":null,"draft":false,"review":"approved","ci":"pass","conflict":false,"updatedAt":"2026-01-01T00:00:00Z","radar":"ready_merge","additions":120,"deletions":14},"latestRun":{"runId":"build@1:1","workflow":"build","status":"waiting","waitingQuestion":"Three tries or five?","launchSession":"claude-code/snd-1","currentStepTitle":"Write the retry","completedSteps":1,"totalSteps":4,"steps":{{{Steps}}}},"status":{"word":"Needs you","tone":"waiting","line":"Asks: three tries or five?","needsYou":true},"worktrees":["/w/1"],"sessions":["claude-code/snd-1"],"hadAgent":true,"partOf":"AW-400","subtasks":{"done":1,"total":2,"children":[{"issueKey":"AW-413","title":"Count the failed tries","stateType":"completed","state":"Done"},{"issueKey":"AW-414","title":"Tell the owner after the last one","stateType":"started","state":"In Progress"}]}}""";

    private static string Board { get; } = $$$"""
        {"boards":null,"board":{"board":{{{Row}}},"cards":[
        {{{First}}},
        {"card":{"id":"card_2","column":"In Progress","title":"Dark mode for the settings page","issueKey":"AW-398","version":1,"handsOff":true},"status":{"word":"Running","tone":"active","line":"Writes the colours"},"sessions":["codex/s2"],"hadAgent":true},
        {"card":{"id":"card_5","column":"To Do","title":"Show the last export's time on the orders page","version":1,"labels":"orders"}},
        {"card":{"id":"card_6","column":"To Do","title":"Move every reader of the customer table to the new address column, then drop the old one without stopping the nightly importer","issueKey":"acme/warehouse-reports#1204","version":1}},
        {"card":{"id":"card_7","column":"In Review","title":"Fewer queries on the basket page","issueKey":"AW-377","primaryPr":"acme/shop#71","version":2},"pr":{"pr":"acme/shop#71","title":"Fewer queries","author":"dev","url":null,"draft":false,"review":"changes_requested","ci":"fail","conflict":true,"updatedAt":"2026-01-01T00:00:00Z","radar":"ci_failing_idle"},"hadAgent":true},
        {"card":{"id":"card_8","column":"Done","title":"Sort the receipts by date","primaryPr":"acme/shop#60","version":5},"prMerged":true,"hadAgent":true}],
        "prOnly":[{"column":"In Review","pr":{"pr":"acme/shop#91","title":"Bump the image library","author":"renovate","url":null,"draft":false,"review":"waiting","ci":"pass","conflict":null,"updatedAt":"2026-01-01T00:00:00Z","radar":"review_waiting"}}],
        "leftBehind":3,
        "removed":[{"id":"card_20","column":"To Do","title":"Try another queue","issueKey":"AW-300","version":2}],
        "finished":[{"id":"card_21","column":"Done","title":"Faster sign in","primaryPr":"acme/shop#55","version":7},{"id":"card_22","column":"Done","title":"New icons for the order states","version":3}],"finishedCount":31}}
        """;

    private const string Rules = """{"board":"brd_1","autoMove":true,"bindings":[{"id":"bnd_1","board":"brd_1","column":"In Progress","event":"enter","actionName":null,"filter":null,"workflow":"build","workflowRevision":3,"specHash":null,"repo":"acme/shop","inputMap":null,"outcomeDestination":"In Review","paused":false,"disabled":false,"revision":1,"updatedAt":"2026-01-01T00:00:00Z"},{"id":"bnd_2","board":"brd_1","column":"In Review","event":"enter","actionName":null,"filter":null,"workflow":"review-pull-request","workflowRevision":1,"specHash":null,"repo":"acme/shop","inputMap":null,"outcomeDestination":null,"paused":true,"disabled":false,"revision":1,"updatedAt":"2026-01-01T00:00:00Z"}]}""";

    private const string Merge = """{"pull":"acme/shop#88","head":"4f2a91c77d0e1b2c3d4e5f60718293a4b5c6d7e8","review":"approved","reviewer":"sam","checks":"Passing","base":"main"}""";

    private const string Blocked = """{"pull":"acme/shop#88","head":"4f2a91c77d0e1b2c3d4e5f60718293a4b5c6d7e8","review":"none","blocker":"GitHub still works out whether this pull request can merge. Check again in a moment.","checks":"Running","base":"main"}""";

    private const string Proof = """{"checkHash":"c1","age":"current","check":["Open the orders page"],"tally":{"times":2,"others":1,"othersHere":0,"withoutVerdict":0},"proof":{"oldCommit":"1111111aaaa","newCommit":"2222222bbbb","at":"2026-01-01T00:00:00Z","verdict":"fixed","reason":"The check failed before the repair and passes with it.","pictures":["old","new"],"steps":["Open the orders page","Expect the export's time under the title"]},"status":"proven"}""";

    // a small grey square
    private const string Png = """{"png":"iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="}""";

    /// <summary>What the busy board's computer answers.</summary>
    /// <param name="path">The route.</param>
    /// <param name="sample">"all", or what is missing: "no-proof", "no-picture" or "no-merge".</param>
    /// <returns>The answer, or null for a route that isn't about this board.</returns>
    internal static string? Answer(string path, string sample) => path switch
    {
        "/sindri/boards" => $$"""{"boards":[{{Row}}]}""",
        "/sindri/boards/brd_1" => Board,
        "/sindri/boards/brd_1/bindings" => Rules,
        "/sindri/board-cards/card_1/merge" => string.Equals(sample, "no-merge", StringComparison.Ordinal) ? Blocked : Merge,
        "/sindri/board-cards/card_1/proof" => string.Equals(sample, "no-proof", StringComparison.Ordinal) ? "{}" : Proof,
        "/sindri/board-cards/card_1/proof/old" => Png,
        "/sindri/board-cards/card_1/proof/new" => string.Equals(sample, "no-picture", StringComparison.Ordinal) ? """{"png":""}""" : Png,
        _ => null,
    };
}

namespace Aw.Sindri.Core.Graph.Templates;

internal static partial class BoardPipeline
{
    private const string Human =
        "var actor = input?.GetValue<string>();\n" +
        "if (actor is null || !actor.StartsWith(\"human:\", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(actor[6..]))\n" +
        "    throw new InvalidOperationException(\"A human must decide the plan\");\n" +
        "return JsonValue.Create(true);";

    private const string Verify =
        "var pair = JsonNode.Parse(input!.GetValue<string>())!;\n" +
        "if (pair[\"after\"]?[\"handsOff\"]?.GetValue<bool>() != false ||\n" +
        "    !JsonNode.DeepEquals(pair[\"before\"], pair[\"after\"]))\n" +
        "    throw new InvalidOperationException(\"Card changed. Start a fresh plan\");\n" +
        "return JsonValue.Create(true);";

    // Keep the mapping in the revision the owner reviews. A profile name need not match the repository basename.
    private const string Binding =
        "const string repository = \"REPLACE_OWNER/REPLACE_REPO\";\n" +
        "const string profile = \"REPLACE_PROFILE\";\n" +
        "var data = JsonNode.Parse(input!.GetValue<string>())!;\n" +
        "var card = data[\"card\"]!;\n" +
        "var request = data[\"request\"]!;\n" +
        "if (repository.StartsWith(\"REPLACE_\", StringComparison.Ordinal) || profile.StartsWith(\"REPLACE_\", StringComparison.Ordinal)\n" +
        "    || string.IsNullOrWhiteSpace(profile) || !string.Equals(card[\"boardRepo\"]?.GetValue<string>(), repository, StringComparison.OrdinalIgnoreCase))\n" +
        "    throw new InvalidOperationException(\"Bind this workflow to the board repository and profile checkout first\");\n" +
        "if (card[\"handsOff\"]?.GetValue<bool>() != false || card[\"version\"]?.GetValue<long>() != request[\"version\"]?.GetValue<long>()\n" +
        "    || card[\"cardId\"]?.GetValue<string>() != request[\"cardId\"]?.GetValue<string>())\n" +
        "    throw new InvalidOperationException(\"Card paused or stale\");\n" +
        "var spec = request[\"spec\"]?.GetValue<string>();\n" +
        "if (string.IsNullOrWhiteSpace(spec) || string.IsNullOrWhiteSpace(request[\"revision\"]?.GetValue<string>()))\n" +
        "    throw new InvalidOperationException(\"Supply the original acceptance criteria and their revision\");\n" +
        "string task;";

    private const string Stage =
        "task = request[\"stage\"]?.GetValue<string>() switch\n" +
        "{\n" +
        "    \"scope\" => \"Map the problem to code, data and measurable examples. Produce a PRD with goals, non-goals, uncertain signals and questions.\",\n" +
        "    \"tdd\" => \"Write the technical design against the approved PRD. Trace each goal to a shared owner, boundary tests and deployment order.\",\n" +
        "    \"design\" => \"Check the technical design against existing systems. Describe integration boundaries, failure modes, rollout and recovery.\",\n" +
        "    \"tickets\" => \"Produce ordered issue drafts with dependencies, owning files, acceptance criteria and proof per ticket. Flag uncovered requirements.\",\n" +
        "    \"alpha\" => \"Exercise the integrated product against the original goals and approved amendments. Report observed vs expected outcomes and missing evidence.\",\n" +
        "    _ => throw new InvalidOperationException(\"Unknown stage\")\n" +
        "};\n" +
        "if (request[\"stage\"]?.GetValue<string>() != \"scope\" && string.IsNullOrWhiteSpace(request[\"prior\"]?.GetValue<string>()))\n" +
        "    throw new InvalidOperationException(\"Supply the approved previous deliverable\");";

    private const string Planning =
        "if (string.IsNullOrWhiteSpace(card[\"issueKey\"]?.GetValue<string>()))\n" +
        "    throw new InvalidOperationException(\"Bind a tracker issue before planning\");\n" +
        "task = \"Plan only. Compare the issue with the original spec, locate existing logic and propose tests, implementation, migration and rollback. Do not implement.\";";

    private const string Feedback =
        "var pr = card[\"primaryPr\"]?.GetValue<string>();\n" +
        "if (pr is null || !pr.StartsWith(repository + \"#\", StringComparison.OrdinalIgnoreCase) ||\n" +
        "    !string.Equals(request[\"pr\"]?.GetValue<string>(), pr, StringComparison.OrdinalIgnoreCase) ||\n" +
        "    !Regex.IsMatch(request[\"head\"]?.GetValue<string>() ?? \"\", @\"\\A[0-9a-f]{40}\\z\"))\n" +
        "    throw new InvalidOperationException(\"Use the bound PR and full head SHA\");\n" +
        "var kind = request[\"event\"]?.GetValue<string>();\n" +
        "var body = request[\"body\"]?.GetValue<string>();\n" +
        "var author = request[\"author\"]?.GetValue<string>();\n" +
        "var sender = request[\"sender\"]?.GetValue<string>();\n" +
        "var action = kind switch\n" +
        "{\n" +
        "    \"ci\" when request[\"conclusion\"]?.GetValue<string>() is \"failure\" or \"timed_out\" or \"action_required\" => \"Reproduce the failed check and isolate the smallest correction.\",\n" +
        "    \"conflict\" => \"Identify conflicting changes, lost behavior and safe resolution order.\",\n" +
        "    \"queue\" => \"Diagnose why the PR left the merge queue. Report the next check or owner.\",\n" +
        "    \"merged\" => \"Compare the merged diff with findings. Separate fixed, deferred, rejected and unknown. Propose a regression fixture for repeated misses.\",\n" +
        "    \"review\" when !string.IsNullOrWhiteSpace(body) && !string.IsNullOrWhiteSpace(sender) && !string.IsNullOrWhiteSpace(author)\n" +
        "        && !string.Equals(sender, author, StringComparison.OrdinalIgnoreCase)\n" +
        "        && (request[\"actorType\"]?.GetValue<string>() == \"User\" ||\n" +
        "            (request[\"actorType\"]?.GetValue<string>() == \"Bot\" && string.Equals(sender, \"cursor[bot]\", StringComparison.OrdinalIgnoreCase) && request[\"inline\"]?.GetValue<bool>() == true))\n" +
        "        => \"Verify the finding against current code and propose the smallest fix and failing regression test.\",\n" +
        "    _ => null\n" +
        "};\n" +
        "if (action is null) return new JsonObject { [\"act\"] = false };\n" +
        "task = \"Inspect the supplied head with git. Stop if missing or superseded. Do not edit the PR. \" + action;";

    private static string Route(string kind)
    {
        var task = kind switch
        {
            Project => Stage,
            Plan => Planning,
            FollowUp => Feedback,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return Binding + "\n" + task + "\nreturn new JsonObject { [\"act\"] = true, [\"repo\"] = profile, [\"task\"] = task, [\"context\"] = data };";
    }
}

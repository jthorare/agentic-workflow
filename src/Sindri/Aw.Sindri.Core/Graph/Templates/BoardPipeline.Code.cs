using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Graph.Templates;

internal static partial class BoardPipeline
{
    // why: the node's code is compiled on its own and can't call OwnerApproval, so its prefixes are written into it. It can't look a device up either, so a device revoked after its yes still counts here (issue 5654).
    private static readonly string _human =
        "string[] owner = [\"" + string.Join("\", \"", OwnerApproval.ActorPrefixes) + "\"];\n" +
        "var actor = input?.GetValue<string>();\n" +
        "if (actor is null || !owner.Any(p => actor.StartsWith(p, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(actor[p.Length..])))\n" +
        "    throw new InvalidOperationException(\"A human must decide the plan\");\n" +
        "return JsonValue.Create(true);";

    private const string Verify =
        "var pair = JsonNode.Parse(input!.GetValue<string>())!;\n" +
        "var before = pair[\"before\"] as JsonObject ?? new JsonObject();\n" +
        "var after = pair[\"after\"] as JsonObject ?? new JsonObject();\n" +
        "foreach (var card in new[] { before, after })\n" +
        "{\n" +
        // why: the state comes from a synced record, not from the card, and a failed sync must not end a run a person approved
        "    card.Remove(\"primaryPrState\");\n" +
        // why: a run links its own step's session and branch to the card while it works (#6704); a link added by anyone else still counts
        "    var links = card[\"links\"] as JsonArray;\n" +
        "    for (var i = (links?.Count ?? 0) - 1; i >= 0; i--)\n" +
        "    {\n" +
        "        var kind = links![i]?[\"kind\"]?.GetValue<string>();\n" +
        "        var linkedBy = links[i]?[\"from\"]?.GetValue<string>();\n" +
        // why 'run start': the run that starts again after 'revise' has the first run's picture of the card, and its own start linked it since (#6753).
        // This step can't know its own run's id, so the start of any other run on the card doesn't count either
        "        if (kind == \"run\" && linkedBy == \"run start\"\n" +
        "            || kind is \"session\" or \"branch\" && linkedBy?.StartsWith(\"run \", StringComparison.Ordinal) == true)\n" +
        "            links.RemoveAt(i);\n" +
        "    }\n" +
        "}\n" +
        // why: the error names the fields only; a card's text is private and untrusted
        "var changed = before.Select(static f => f.Key).Union(after.Select(static f => f.Key))\n" +
        "    .Where(name => !JsonNode.DeepEquals(before[name], after[name])).ToList();\n" +
        "if (after[\"handsOff\"]?.GetValue<bool>() != false && !changed.Contains(\"handsOff\"))\n" +
        "    changed.Add(\"handsOff\");\n" +
        "if (changed.Count > 0)\n" +
        "    throw new InvalidOperationException(\"Card changed: \" + string.Join(\", \", changed) + \". Start a fresh plan\");\n" +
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

    // The frozen brief's effective digest (the scoping packet's scope.json): every project and plan run is bound to it.
    private const string Scope =
        "var scope = request[\"scopeDigest\"]?.GetValue<string>() ?? \"\";\n" +
        "if (!Regex.IsMatch(scope, @\"\\Asha256:[0-9a-f]{64}\\z\"))\n" +
        "    throw new InvalidOperationException(\"Supply the frozen brief's scope digest (sha256 and 64 hex digits)\");";

    private const string Stage =
        "task = request[\"stage\"]?.GetValue<string>() switch\n" +
        "{\n" +
        "    \"scope\" => \"scope\",\n" +
        "    \"tdd\" => \"tdd\",\n" +
        "    \"design\" => \"design\",\n" +
        "    \"tickets\" => \"tickets\",\n" +
        "    \"alpha\" => \"alpha\",\n" +
        "    _ => throw new InvalidOperationException(\"Unknown stage\")\n" +
        "};\n" +
        "if (request[\"stage\"]?.GetValue<string>() != \"scope\" && string.IsNullOrWhiteSpace(request[\"prior\"]?.GetValue<string>()))\n" +
        "    throw new InvalidOperationException(\"Supply the approved previous deliverable\");\n" +
        "if (task != \"scope\" && request[\"priorScopeDigest\"]?.GetValue<string>() != scope)\n" +
        "    throw new InvalidOperationException(\"Scope changed since the previous deliverable was approved. Approve it again under the new scope, then rerun\");";

    private const string Planning =
        "if (string.IsNullOrWhiteSpace(card[\"issueKey\"]?.GetValue<string>()))\n" +
        "    throw new InvalidOperationException(\"Bind a tracker issue before planning\");\n" +
        "var draft = card[\"primaryPr\"]?.GetValue<string>();\n" +
        "var state = card[\"primaryPrState\"]?.GetValue<string>();\n" +
        "if (!string.IsNullOrWhiteSpace(draft) && state != \"merged\")\n" +
        "    return new JsonObject { [\"act\"] = false, [\"draft\"] = draft, [\"reason\"] = \"Nothing was built. The card's pull request \" + draft\n" +
        "        + (state == \"closed\" ? \" was closed without being merged.\" : \" is not known to be merged.\") };\n" +
        "task = \"plan\";";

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
        "    \"ci\" when request[\"conclusion\"]?.GetValue<string>() is \"failure\" or \"timed_out\" or \"action_required\" => \"ci\",\n" +
        "    \"conflict\" => \"conflict\",\n" +
        "    \"queue\" => \"queue\",\n" +
        "    \"merged\" => \"merged\",\n" +
        "    \"review\" when !string.IsNullOrWhiteSpace(body) && !string.IsNullOrWhiteSpace(sender) && !string.IsNullOrWhiteSpace(author)\n" +
        "        && !string.Equals(sender, author, StringComparison.OrdinalIgnoreCase)\n" +
        "        && (request[\"actorType\"]?.GetValue<string>() == \"User\" ||\n" +
        "            (request[\"actorType\"]?.GetValue<string>() == \"Bot\" && string.Equals(sender, \"cursor[bot]\", StringComparison.OrdinalIgnoreCase) && request[\"inline\"]?.GetValue<bool>() == true))\n" +
        "        => \"review\",\n" +
        "    _ => null\n" +
        "};\n" +
        "if (action is null) return new JsonObject { [\"act\"] = false };\n" +
        "task = action;";

    private static string Route(string kind)
    {
        var task = kind switch
        {
            Project => Scope + "\n" + Stage,
            Plan => Scope + "\n" + Planning,
            FollowUp => Feedback,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var bound = kind == FollowUp ? string.Empty : ", [\"scopeDigest\"] = scope";
        return Binding + "\n" + task + "\nreturn new JsonObject { [\"act\"] = true, [\"repo\"] = profile, [\"task\"] = task, [\"context\"] = data" + bound + " };";
    }
}

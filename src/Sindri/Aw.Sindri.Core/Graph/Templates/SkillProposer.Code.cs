namespace Aw.Sindri.Core.Graph.Templates;

internal static partial class SkillProposer
{
    /// <summary>
    /// 'check', once at the start: fails the run, naming what is missing, when the payload has no 'repo' (the toolkit repo's name in the profile, where the
    /// agent works) or no 'findings' list, before any model or agent is asked. Output: repo, findings (the count of all of them), top (the first
    /// <paramref name="top"/> findings, which 'each' loops over: a for_each fails on a list longer than its maxItems, it never cuts one).
    /// </summary>
    /// <param name="top">How many findings to hand on.</param>
    /// <returns>The code body.</returns>
    public static string CheckCode(int top) => Lines(
    [
        "var payload = input as JsonObject;",
        "var repo = payload?[\"repo\"] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : string.Empty;",
        "if (repo.Length == 0)",
        "{",
        "    throw new InvalidOperationException(\"the payload needs 'repo': the toolkit repo's name in your profile, where the agent drafts the edit; put it next to 'findings'\");",
        "}",
        "",
        "if (payload?[\"findings\"] is not JsonArray findings)",
        "{",
        "    throw new InvalidOperationException(\"the payload needs 'findings': the list a steering-miner run's rank step hands on\");",
        "}",
        "",
        "var first = new JsonArray();",
        $"for (var i = 0; i < findings.Count && i < {top.ToString(System.Globalization.CultureInfo.InvariantCulture)}; i++)",
        "{",
        "    first.Add(findings[i]?.DeepClone());",
        "}",
        "",
        "return new JsonObject { [\"repo\"] = repo, [\"findings\"] = findings.Count, [\"top\"] = first };",
    ]);

    /// <summary>
    /// 'pick', once per finding: keeps the matched skill only when the catalog has that exact name, else 'none'; the reason is cut to 300 characters. Output: skill, why.
    /// </summary>
    public static string PickCode { get; } = Lines(
    [
        "var doc = (input is JsonValue packed && packed.TryGetValue<string>(out var json) ? JsonNode.Parse(json) : input) as JsonObject;",
        "var names = new HashSet<string>(StringComparer.Ordinal);",
        "foreach (var item in doc?[\"skills\"] as JsonArray ?? new JsonArray())",
        "{",
        "    if (Str((item as JsonObject)?[\"name\"]) is { Length: > 0 } name)",
        "    {",
        "        _ = names.Add(name);",
        "    }",
        "}",
        "",
        "var answer = doc?[\"answer\"] as JsonObject;",
        "var skill = Str(answer?[\"skill\"])?.Trim() ?? string.Empty;",
        "var why = Str(answer?[\"why\"])?.Trim() ?? string.Empty;",
        "return new JsonObject { [\"skill\"] = names.Contains(skill) ? skill : \"none\", [\"why\"] = why.Length > 300 ? why[..300] : why };",
        "",
        "static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;",
    ]);

    /// <summary>
    /// 'pin', review-learning-v1 only, once at the start: fails the run, naming each one missing, unless the payload pins graphRevision, sourceWindow,
    /// classifier, targetSkillRevision, fixtureManifestDigest and evaluationPolicy as non-blank strings, so two runs are compared only on the same footing.
    /// Output: the six pins.
    /// </summary>
    public static string PinCode { get; } = Lines(
    [
        "var payload = input as JsonObject;",
        "string[] names = [\"graphRevision\", \"sourceWindow\", \"classifier\", \"targetSkillRevision\", \"fixtureManifestDigest\", \"evaluationPolicy\"];",
        "var pins = new JsonObject();",
        "var missing = new List<string>();",
        "foreach (var name in names)",
        "{",
        "    if (payload?[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.Trim().Length > 0)",
        "    {",
        "        pins[name] = text.Trim();",
        "    }",
        "    else",
        "    {",
        "        missing.Add(name);",
        "    }",
        "}",
        "",
        "if (missing.Count > 0)",
        "{",
        "    throw new InvalidOperationException(\"the payload needs every run pin; missing: \" + string.Join(\", \", missing));",
        "}",
        "",
        "return pins;",
    ]);

    /// <summary>
    /// 'entry', once per draft: the skill, the agent's report (malformed files dropped, at most 20) and the branch and commit the draft is on. The draft is
    /// 'ready' only when the report has a failing example, a counterexample, an owner and a retirement condition ('missing' names the absent ones) and no
    /// text field it returns (the files included) carries a local path, a session ref, an email address or a token ('leaks' names the field and the
    /// kind); else it is 'held'. It reads the agent's report only, never the commit, so 'ready' says nothing about the diff: the owner reads that first.
    /// Output: skill, title, rationale, description, files, checks, failing_example, counterexample, owner, retire_when, branch, commit, status, missing, leaks.
    /// </summary>
    public static string EntryCode { get; } = Lines(
    [
        "var doc = (input is JsonValue packed && packed.TryGetValue<string>(out var json) ? JsonNode.Parse(json) : input) as JsonObject;",
        "var report = doc?[\"report\"] as JsonObject;",
        "var files = new JsonArray();",
        "foreach (var file in report?[\"files\"] as JsonArray ?? new JsonArray())",
        "{",
        "    if (Str(file) is { Length: > 0 and <= 200 } path && files.Count < 20)",
        "    {",
        "        files.Add((JsonNode)path);",
        "    }",
        "}",
        "",
        "var missing = new JsonArray();",
        "foreach (var field in new[] { \"failing_example\", \"counterexample\", \"owner\", \"retire_when\" })",
        "{",
        "    if (string.IsNullOrWhiteSpace(Str(report?[field])))",
        "    {",
        "        missing.Add((JsonNode)field);",
        "    }",
        "}",
        "",
        """(string Kind, string Pattern)[] kinds = [("path", @"(?:/Users/|/home/)"), ("session", @"transcript:"), ("address", @"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}"), ("token", @"\b(?:ghp_|gho_|ghs_|github_pat_|sk-)[A-Za-z0-9_-]{8,}")];""",
        "var texts = new List<(string Field, string Text)>();",
        "foreach (var field in new[] { \"title\", \"rationale\", \"description\", \"checks\", \"failing_example\", \"counterexample\", \"owner\", \"retire_when\" })",
        "{",
        "    texts.Add((field, Str(report?[field]) ?? string.Empty));",
        "}",
        "",
        "foreach (var file in files)",
        "{",
        "    texts.Add((\"files\", Str(file) ?? string.Empty));",
        "}",
        "",
        "var leaks = new JsonArray();",
        "var seen = new HashSet<string>(StringComparer.Ordinal);",
        "foreach (var (field, text) in texts)",
        "{",
        "    foreach (var (kind, pattern) in kinds)",
        "    {",
        "        if (Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) && seen.Add($\"{field}: {kind}\"))",
        "        {",
        "            leaks.Add((JsonNode)$\"{field}: {kind}\");",
        "        }",
        "    }",
        "}",
        "",
        "return new JsonObject",
        "{",
        "    [\"skill\"] = Str((doc?[\"pick\"] as JsonObject)?[\"skill\"]) ?? \"none\",",
        "    [\"title\"] = Cut(Str(report?[\"title\"]), 200),",
        "    [\"rationale\"] = Cut(Str(report?[\"rationale\"]), 500),",
        "    [\"description\"] = Cut(Str(report?[\"description\"]), 1000),",
        "    [\"files\"] = files,",
        "    [\"checks\"] = Cut(Str(report?[\"checks\"]), 500),",
        "    [\"failing_example\"] = Cut(Str(report?[\"failing_example\"]), 500),",
        "    [\"counterexample\"] = Cut(Str(report?[\"counterexample\"]), 500),",
        "    [\"owner\"] = Cut(Str(report?[\"owner\"]), 200),",
        "    [\"retire_when\"] = Cut(Str(report?[\"retire_when\"]), 500),",
        "    [\"branch\"] = Str(doc?[\"branch\"]) ?? string.Empty,",
        "    [\"commit\"] = Str(doc?[\"commit\"]) ?? string.Empty,",
        "    [\"status\"] = missing.Count == 0 && leaks.Count == 0 ? \"ready\" : \"held\",",
        "    [\"missing\"] = missing,",
        "    [\"leaks\"] = leaks,",
        "};",
        "",
        "static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;",
        "",
        "static string Cut(string? text, int chars) => text is null ? string.Empty : text.Length > chars ? text[..chars] : text;",
    ]);

    /// <summary>
    /// 'summary', once at the end: one line per draft, how many of the looped findings had no skill, and how many findings were past the top ones. Only a
    /// draft marked 'ready' counts; any other status, or none, is held, and its line names the skill, why and the branch but never the title, which may be
    /// the leak (the text is the notify body). Output: count (ready drafts), held, text.
    /// </summary>
    public static string SummaryCode { get; } = Lines(
    [
        "var doc = (input is JsonValue packed && packed.TryGetValue<string>(out var json) ? JsonNode.Parse(json) : input) as JsonObject;",
        "var drafts = doc?[\"drafts\"] as JsonArray ?? new JsonArray();",
        "var findings = doc?[\"findings\"] is JsonValue count && count.TryGetValue<int>(out var n) ? n : 0;",
        "var lines = new List<string>();",
        "var held = 0;",
        "foreach (var draft in drafts)",
        "{",
        "    var row = draft as JsonObject;",
        "    if (!string.Equals(Str(row?[\"status\"]), \"ready\", StringComparison.Ordinal))",
        "    {",
        "        held++;",
        "        var why = string.Join(\"; \", new[] { List(row?[\"missing\"], \"missing \"), List(row?[\"leaks\"], \"leaks \") }.Where(static w => w.Length > 0));",
        "        lines.Add($\"- held, {Str(row?[\"skill\"])} ({(why.Length > 0 ? why : \"not marked ready\")}; branch {Str(row?[\"branch\"])})\");",
        "        continue;",
        "    }",
        "",
        "    lines.Add($\"- {Str(row?[\"skill\"])}: {Str(row?[\"title\"])} (branch {Str(row?[\"branch\"])})\");",
        "}",
        "",
        "var given = doc?[\"given\"] is JsonValue all && all.TryGetValue<int>(out var g) ? g : findings;",
        "var missing = Math.Max(0, findings - drafts.Count);",
        "if (missing > 0)",
        "{",
        "    lines.Add(missing == 1 ? \"1 finding had no skill\" : $\"{missing} findings had no skill\");",
        "}",
        "",
        "if (given > findings)",
        "{",
        "    lines.Add(given - findings == 1 ? $\"1 more finding was past the top {findings} and got no draft\" : $\"{given - findings} more findings were past the top {findings} and got no draft\");",
        "}",
        "",
        "if (lines.Count == 0)",
        "{",
        "    lines.Add(\"No finding to draft.\");",
        "}",
        "",
        "return new JsonObject { [\"count\"] = drafts.Count - held, [\"held\"] = held, [\"text\"] = string.Join(\"\\n\", lines) };",
        "",
        "static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;",
        "",
        "static string List(JsonNode? node, string head) => node is JsonArray { Count: > 0 } items ? head + string.Join(\", \", items.Select(static i => Str(i))) : string.Empty;",
    ]);

    // why: the bodies are kept as lines joined with "\n", never a multi-line literal (MA0136), so the text the runner compiles is the same on every OS
    private static string Lines(string[] lines) => string.Join('\n', lines);
}

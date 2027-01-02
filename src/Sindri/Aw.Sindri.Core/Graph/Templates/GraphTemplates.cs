namespace Aw.Sindri.Core.Graph.Templates;

/// <summary>The starter templates. Each call builds fresh copies, so a caller may edit a spec without changing the next caller's.</summary>
public static partial class GraphTemplates
{
    private static readonly (string Name, string Description, string Json)[] _sources =
    [
        (
            "weekday-check",
            "Every weekday at 7:00 ask the model a question and send a notification only when its answer is flagged.",
            """{"version":1,"name":"Weekday check","nodes":[ {"id":"weekdays","type":"schedule","title":"Every weekday at 7:00","config":{"cron":"0 7 * * 1-5","timezone":"@machine-timezone@"}}, {"id":"check","type":"prompt","title":"Check","config":{"prompt":"Today is {{weekdays.weekday}} ({{weekdays.localDate}}). Is today a Friday? Set flagged to true when it is, and set summary to: Friday: review your open pull requests before the weekend.","output":{"type":"object","required":["flagged","summary"],"properties":{"flagged":{"type":"boolean"},"summary":{"type":"string"}}}}}, {"id":"gate","type":"condition","title":"Flagged?","config":{"when":"check.flagged"}}, {"id":"tell","type":"notify","title":"Tell me","config":{"title":"Needs attention","body":"{{check.summary}}"}} ],"edges":[ {"from":"weekdays","to":"check"}, {"from":"check","to":"gate"}, {"from":"gate","output":"true","to":"tell"} ]}"""),
        (
            "daily-digest",
            "Every day at 9:00 ask the model for a summary and send it as a notification.",
            """{"version":1,"name":"Daily digest","nodes":[ {"id":"daily","type":"schedule","title":"Every day at 9:00","config":{"cron":"0 9 * * *","timezone":"@machine-timezone@"}}, {"id":"digest","type":"prompt","title":"Write the digest","config":{"prompt":"Today is {{daily.weekday}} ({{daily.localDate}}). Write one short line for the start of the day: the weekday, and one thing worth doing on that day of the week (for example Monday: plan the week, Friday: close open reviews).","output":{"type":"object","required":["summary"],"properties":{"summary":{"type":"string"}}}}}, {"id":"tell","type":"notify","title":"Send it","config":{"title":"Daily digest","body":"{{digest.summary}}"}} ],"edges":[ {"from":"daily","to":"digest"}, {"from":"digest","to":"tell"} ]}"""),
        (
            "manual-notify",
            "A button you press: it sends one notification. The smallest workflow to start from.",
            """{"version":1,"name":"Manual notify","nodes":[ {"id":"start","type":"manual","title":"Run now","config":{}}, {"id":"tell","type":"notify","title":"Tell me","config":{"title":"Hello from a workflow"}} ],"edges":[ {"from":"start","to":"tell"} ]}"""),
        (
            "hello-sindri",
            "Four steps with no account, model or network: make a greeting in code, tell you, and add an item. The setup service makes this one for the first repo.",
            """{"version":1,"name":"Say hello","nodes":[ {"id":"start","type":"manual","title":"Start","config":{}}, {"id":"greet","type":"code","title":"Make a greeting","config":{"code":"return \"Hello from Sindri\";","timeout":"60s"}}, {"id":"tell","type":"notify","title":"Tell me","config":{"title":"hello-sindri","body":"{{greet.result}}"}}, {"id":"add_item","type":"create_item","title":"Add an item","config":{"title":"Hello from Sindri"}} ],"edges":[ {"from":"start","to":"greet"}, {"from":"greet","to":"tell"}, {"from":"tell","to":"add_item"} ]}"""),
        new(
            "pr-review",
            "A tool for agents (workflow_call with 'pull'): a fresh agent that wrote none of the code reviews the pull request's newest head and answers a verdict and findings. It posts nothing.",
            PrReviewJson),
        (
            "pr-failed-logs",
            "A tool for agents (workflow_call with 'pull'): the failed checks of a pull request's newest head, each with the few lines of its log that explain the failure. It only reads.",
            """{"version":1,"name":"Failed checks of a pull request","concurrency":"unlimited","nodes":[ {"id":"start","type":"manual","title":"Which pull request","config":{"inputs":{"pull":"string"}}}, {"id":"failed","type":"pr_failed_checks","title":"Read the failed checks","config":{"pull":"{{trigger.payload.pull}}"}} ],"edges":[ {"from":"start","to":"failed"} ],"result":"failed"}"""),
        (BoardPipeline.Project, "Produce scope, technical design, system design, tickets or alpha QA for a board card. Before you turn it on, put your repository in place of REPLACE_OWNER/REPLACE_REPO and its profile name in place of REPLACE_PROFILE, in the step 'Check the binding and select work'.", BoardPipeline.Json(BoardPipeline.Project)),
        (
            BoardPipeline.Plan,
            "Plan a card, have Claude Code, Codex and Antigravity each review the plan, wait for human approval, "
            + "build locally and review the commit independently. It needs all three agents. "
            + "Before you turn it on, put your repository in place of REPLACE_OWNER/REPLACE_REPO and its profile name in place of REPLACE_PROFILE, "
            + "in the step 'Check the binding and select work'.",
            BoardPipeline.Json(BoardPipeline.Plan)),
        (BoardPipeline.FollowUp, "Triage a card’s CI, conflict, inline review or post-merge feedback on a specific revision. Before you turn it on, put your repository in place of REPLACE_OWNER/REPLACE_REPO and its profile name in place of REPLACE_PROFILE, in the step 'Check the binding and select work'.", BoardPipeline.Json(BoardPipeline.FollowUp)),
        (DeterministicProofGate.Name, DeterministicProofGate.Description, DeterministicProofGate.Json),
        (BoardProofTemplates.CloseName, BoardProofTemplates.CloseDescription, BoardProofTemplates.CloseJson),
        (BoardAutoFill.Name, BoardAutoFill.Description, BoardAutoFill.Json),
        (
            SteeringMiner.Name,
            "Reads the human turns of your agent sessions from the last 7 days: a model labels each turn, and each mistake you corrected at least twice comes back as one finding with its turns.",
            SteeringMiner.Json(fromTranscripts: true)),
        (
            SteeringMiner.PayloadName,
            "The steering miner fed by hand: run it with a payload of batches of human turns, each batch at most 60,000 bytes as JSON, instead of reading the transcripts.",
            SteeringMiner.Json(fromTranscripts: false)),
        (
            SkillProposer.Name,
            "Run it with a payload holding 'findings' (from a steering-miner run) and 'repo' (the toolkit repo's name in your profile): for each of the top 5, a model picks the skill to change and an agent drafts the edit on its own branch.",
            SkillProposer.Json()),
        (
            SkillProposer.ReviewLearningName,
            "The skill proposer for review learning, run by hand: its payload also pins graphRevision, sourceWindow, classifier, targetSkillRevision, fixtureManifestDigest and evaluationPolicy, and the run fails before any model or agent when one is missing.",
            SkillProposer.Json(reviewLearning: true)),
        (
            ToolkitMaintenance.Name,
            "Run it by hand with the six run pins, 'repo' and an inventory of 'candidates': it proposes at most one deletion, only of a target nothing could still depend on and a deterministic check covers.",
            ToolkitMaintenance.Json()),
    ];

    /// <summary>Every template, in the order they are listed.</summary>
    public static IReadOnlyList<GraphTemplate> All => [.. _sources.Select(Build)];

    /// <summary>Finds a template by name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="ci">The repo's CI to read, or null for the plain template. Only weekday-check and daily-digest use it.</param>
    /// <returns>The template, or null.</returns>
    public static GraphTemplate? Find(string name, GitHubCiSource? ci = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (ci is not null && CiTemplate(name, ci) is { } withCi)
        {
            return withCi;
        }

        var source = _sources.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal));
        return source.Name is null ? null : Build(source);
    }

    // why: a starter that fires at 7:00 Pacific on any box is wrong for most owners; use this machine's zone, and UTC when the OS names it in a form the cron reader doesn't know
    private static string MachineTimezone() => TimeZoneInfo.Local.HasIanaId ? TimeZoneInfo.Local.Id : "UTC";

    private static GraphTemplate Build((string Name, string Description, string Json) source)
    {
        // why: the JSON is ours and tested to parse; a failure here is a bug in the text above, not an expected error.
        var parsed = GraphJson.Parse(source.Json.Replace("@machine-timezone@", MachineTimezone(), StringComparison.Ordinal));
        return parsed.IsSuccess
            ? new GraphTemplate(source.Name, source.Description, parsed.Value)
            : throw new InvalidOperationException($"template '{source.Name}' does not parse: {parsed.Error.Message}");
    }
}

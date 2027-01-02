namespace Aw.Sindri.Core.Text;

/// <summary>The fence plans of the boards' newer reads.</summary>
public sealed partial record FencePlan
{
    /// <summary>board_pr_radar for a fenced caller (Boards PR 8, D14): the forge text of each PR the radar flags (title, author, the PR reference and the board's name). The Mate reads this to answer "which open PRs are getting left behind?", so none of it may act as an instruction. Raw PR bodies and comments are never in the answer.</summary>
    public static FencePlan BoardPrRadar { get; } = new("sindri:board", [new("prs[].title"), new("prs[].author"), new("prs[].pr"), new("prs[].board")]);

    /// <summary>board_create and board_settings_update for a fenced caller: the board's name.</summary>
    public static FencePlan BoardCreated { get; } = new("sindri:board", [new("board.name"), new("board.proofRunner.command[]")]);

    /// <summary>POST /sindri/boards/{board}/sync-linear and board_sync_linear for a fenced caller (issue 5524): the project key.</summary>
    public static FencePlan BoardLinearSynced { get; } = new("sindri:board", [new("projectKey")]);

    /// <summary>GET /sindri/boards/{board}/numbers for a fenced caller: the board's name, the rescued cards' titles and the repeated steps' workflow and node names.</summary>
    public static FencePlan BoardNumbers { get; } = new("sindri:board",
        [new("board"), new("numbers.rescues.named[].title"), new("numbers.repeats.named[].workflow"),
            new("numbers.repeats.named[].step"), .. OutcomeTexts("numbers.proofs.topOutcomes[].")]);

    /// <summary>Fence proof steps, evidence and outcome text for a session caller.</summary>
    public static FencePlan FixProof { get; } = new("sindri:board",
        [new("check[]"), new("proof.steps[]"), new("proof.reason"), new("proof.oldNamedBy"), new("proof.runs[].reason"),
            new("proof.provenance"), new("proof.subjectiveApprovedBy"),
            new("evidence[].ref"), new("evidence[].path"), .. OutcomeTexts("proof.outcomes[].")]);

    /// <summary>A board's outcomes: the card titles and every comparison text come from people and programs.</summary>
    public static FencePlan BoardOutcomes { get; } = new("sindri:board",
        [new("outcomes[].cardTitle"), new("outcomes[].provenance"), .. OutcomeTexts("outcomes[].outcome.")]);

    private static IEnumerable<FenceField> OutcomeTexts(string prefix) =>
        OutcomeFields.Names.Select(name => new FenceField(prefix + name));

    private static class OutcomeFields
    {
        internal static readonly string[] Names = ["headline", "metric", "before", "after", "delta", "unit", "evidenceRef"];
    }

    /// <summary>POST /sindri/boards/{board}/bindings, state update and board_binding_* MCP writes for a fenced caller: action name, filter strings and input templates.</summary>
    public static FencePlan BoardBinding { get; } = new("sindri:board",
    [
        new("binding.actionName"), new("binding.filter.issueKeyPrefix"), new("binding.filter.sourceKind"),
        new("binding.filter.titleContains"), new("binding.inputMap", EveryString: true), new("binding.skills[].args"),
    ]);

    /// <summary>GET /sindri/boards/{board}/bindings and board_bindings_list for a fenced caller: action names, filter strings and input templates.</summary>
    public static FencePlan BoardBindings { get; } = new("sindri:board",
    [
        new("bindings[].actionName"), new("bindings[].filter.issueKeyPrefix"), new("bindings[].filter.sourceKind"),
        new("bindings[].filter.titleContains"), new("bindings[].inputMap", EveryString: true),
        new("skillRules[].actionName"), new("skillRules[].filter.issueKeyPrefix"), new("skillRules[].filter.sourceKind"), new("skillRules[].filter.titleContains"),
        new("skillRules[].skills[].args"),
    ]);

    /// <summary>A card agent's question to the home Mate and its answer (issue 6109): both texts are untrusted data.</summary>
    public static FencePlan MateAsk { get; } = new("sindri:mate-ask", [new("question", AuthorField: "askedBy"), new("answer", AuthorField: "answeredBy")]);
}

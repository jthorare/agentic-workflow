namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The blocks this build has, by type name: the catalog the validator reads and the engine runs from.</summary>
public sealed class GraphBlockRegistry : IGraphBlockCatalog
{
    private readonly Dictionary<string, IGraphBlock> _blocks = new(StringComparer.Ordinal);

    /// <summary>Makes a registry of <paramref name="blocks"/>.</summary>
    /// <param name="blocks">The blocks; two with one type name is an error.</param>
    public GraphBlockRegistry(IEnumerable<IGraphBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (var block in blocks)
        {
            if (!_blocks.TryAdd(block.Type, block))
            {
                throw new ArgumentException($"two blocks are named '{block.Type}'", nameof(blocks));
            }
        }

        Types = _blocks.ToDictionary(static p => p.Key, static p => (IGraphBlockType)p.Value, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, IGraphBlockType> Types { get; }

    /// <summary>The blocks of PR 6 (schedule, manual, condition, notify and prompt), PR 7 (run_agent), PR 11 (connection_event), PR 9 loops (for_each and collect) and any <paramref name="more"/> a later PR adds (PR 9 flow blocks).</summary>
    /// <param name="notify">Where 'notify' writes.</param>
    /// <param name="model">What 'prompt' asks.</param>
    /// <param name="forEachLimits">Where 'for_each' reads its defaults; null takes <see cref="ForEachLimits.Defaults"/>.</param>
    /// <param name="more">Further blocks, such as <see cref="FlowBlocks"/>; null for none.</param>
    /// <returns>The registry.</returns>
    public static GraphBlockRegistry Standard(INotifyPort notify, IGraphModelPort model, IForEachLimitSource? forEachLimits = null, IEnumerable<IGraphBlock>? more = null) =>
        new([
            new ScheduleBlock(), new ConnectionEventBlock(), new ManualBlock(), new ConditionBlock(), new NotifyBlock(notify), new PromptBlock(model),
            new ForEachBlock(forEachLimits ?? new DefaultForEachLimits()), new CollectBlock(), new RunAgentBlock(), new RunOutcomeBlock(),
            .. more ?? [],
        ]);

    /// <summary>The blocks of agent-first PR 9 part C: only_new, create_item, run_workflow, the workflow_call trigger and http.</summary>
    /// <param name="seen">What 'only_new' remembers.</param>
    /// <param name="items">Where 'create_item' makes the item.</param>
    /// <param name="calls">Where 'run_workflow' starts the other workflow.</param>
    /// <param name="http">Where 'http' sends its request.</param>
    /// <returns>The five blocks.</returns>
    public static IReadOnlyList<IGraphBlock> FlowBlocks(IGraphSeenStore seen, ICreateItemPort items, IGraphCallPort calls, IGraphHttpPort http) =>
        [new OnlyNewBlock(seen), new CreateItemBlock(items), new RunWorkflowBlock(calls), new WorkflowCallTrigger(), new HttpBlock(http)];

    /// <summary>The parking blocks of agent-first PR 9 part B: wait and ask_owner.</summary>
    /// <param name="questions">Where 'ask_owner' writes.</param>
    /// <param name="clock">The clock 'wait' and 'ask_owner' read.</param>
    /// <returns>The two blocks.</returns>
    public static IReadOnlyList<IGraphBlock> ParkingBlocks(IQuestionPort questions, TimeProvider clock) =>
        [new WaitBlock(clock), new AskOwnerBlock(questions, clock)];

    /// <summary>The blocks that read a pull request: 'pr_wait' (#5511 PR 1) waits for its checks, merge or attention on a durable timer, never a polling loop; 'pr_failed_checks' (issue 6774) says why its checks failed.</summary>
    /// <param name="pulls">Reads the pull request (a plain forge GET, so a test run makes it for real).</param>
    /// <returns>The blocks.</returns>
    public static IReadOnlyList<IGraphBlock> PrWaitBlocks(Forge.IPullRequests pulls) => [new PrWaitBlock(pulls), new PrFailedChecksBlock(pulls)];

    /// <summary>The blocks of the review tool (issue 6774): 'pr_head' fetches a pull request's head, 'pr_review_report' makes the review's one result.</summary>
    /// <param name="checkouts">Fetches a head into the profile's checkout.</param>
    /// <param name="pulls">Reads the head as it is now.</param>
    /// <param name="scrubber">Redacts the findings.</param>
    /// <returns>The blocks.</returns>
    public static IReadOnlyList<IGraphBlock> PrReviewBlocks(IPullCheckoutPort checkouts, Forge.IPullRequests pulls, Text.ITextScrubber scrubber) =>
        [new PrHeadBlock(checkouts), new PrReviewReportBlock(pulls, scrubber)];

    /// <summary>The 'workflow_result' block of agent-first PR 9: it reads a finished run's outputs.</summary>
    /// <param name="results">Where 'workflow_result' reads a run.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> ResultBlocks(IGraphResultPort results) => [new WorkflowResultBlock(results)];

    /// <summary>The memory blocks: memory_search (Recall), memory_write (Remember) and memory_forget (Forget).</summary>
    /// <param name="memory">Where the blocks reach the Sindri memory stores.</param>
    /// <returns>The three blocks.</returns>
    public static IReadOnlyList<IGraphBlock> MemoryBlocks(IGraphMemoryPort memory) =>
        [new MemorySearchBlock(memory), new MemoryWriteBlock(memory), new MemoryForgetBlock(memory)];

    /// <summary>The 'code' block of agent-first PR 9 part C: C# through Roslyn in a sandboxed runner process.</summary>
    /// <param name="code">Compiles and runs a 'code' node's body.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> CodeBlocks(ICodeRunPort code) => [new CodeBlock(code)];

    /// <summary>The transcript blocks of issue 3787: transcript_turns (the newest human turns, as batches of refs) and transcript_batch (one batch's text).</summary>
    /// <param name="transcripts">Where the local agent transcripts are read.</param>
    /// <param name="clock">The clock 'transcript_turns' counts 'since' back from.</param>
    /// <returns>The two blocks.</returns>
    public static IReadOnlyList<IGraphBlock> TranscriptBlocks(IGraphTranscriptPort transcripts, TimeProvider clock) =>
        [new TranscriptTurnsBlock(transcripts, clock), new TranscriptBatchBlock(transcripts)];

    /// <summary>The 'skill_catalog' block of issue 3787 piece 4: the toolkit's skills with their descriptions.</summary>
    /// <param name="catalog">Where the skills are read.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> SkillBlocks(ISkillCatalogPort catalog) => [new SkillCatalogBlock(catalog)];

    /// <summary>The 'run_skill' block: a skill block (skills/&lt;skill&gt;/block.yaml) run as one agent session.</summary>
    /// <param name="skills">The skill blocks this process loaded.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> RunSkillBlocks(Skills.ISkillBlocks skills) => [new RunSkillBlock(skills)];

    /// <summary>The board write blocks (Ph3d): board_create, board_card_upsert, board_card_link and board_card_move.</summary>
    /// <param name="boards">Where the blocks create boards, upsert, link and move cards (fenced by <see cref="GraphFence.BoardWrites"/> during test runs).</param>
    /// <returns>The four blocks.</returns>
    public static IReadOnlyList<IGraphBlock> BoardWriteBlocks(IBoardWritePort boards) =>
        [new BoardCreateBlock(boards), new BoardCardUpsertBlock(boards), new BoardCardLinkBlock(boards), new BoardCardMoveBlock(boards)];

    /// <summary>The 'board_settle' block (boards spec REQ-10): removes a merged card's worktrees and moves the card to its board's last column.</summary>
    /// <param name="boards">Settles the card.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> BoardSettleBlocks(IBoardSettlePort boards) => [new BoardSettleBlock(boards)];

    /// <summary>'proof_evaluate' and 'board_card_merge'.</summary>
    /// <param name="proofs">Reads and makes a card's proof.</param>
    /// <param name="merges">Merges a card's pull request.</param>
    /// <returns>The blocks.</returns>
    public static IReadOnlyList<IGraphBlock> ProofBlocks(IProofGatePort proofs, IBoardMergePort merges) =>
        [new ProofEvaluateBlock(proofs), new BoardCardMergeBlock(merges)];

    /// <summary>The 'board_card_wake' block (issue 5979): tells the running agent of a red pull request's card, or says that the workflow has to start one.</summary>
    /// <param name="boards">Finds the card and tells its agent (fenced by <see cref="GraphFence.BoardWake"/> during test runs).</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> BoardWakeBlocks(IBoardWakePort boards) => [new BoardCardWakeBlock(boards)];

    /// <summary>The 'open_draft_pr' block (issue 6266): pushes an agent step's branch and opens the card's draft pull request.</summary>
    /// <param name="pulls">Pushes and opens (fenced by <see cref="GraphFence.DraftPull"/> during test runs).</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> DraftPullBlocks(IDraftPullPort pulls) => [new OpenDraftPrBlock(pulls)];

    /// <summary>The 'triage_answer' block (Boards PR 7): answers a low-risk question for the owner, or holds it.</summary>
    /// <param name="triage">Answers or holds the question.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> TriageBlocks(ITriageAnswerPort triage) => [new TriageAnswerBlock(triage)];

    /// <summary>The 'linear_move_state' block (boards spec REQ-9, REQ-10): moves the Linear issue of the run's card to a named state.</summary>
    /// <param name="linear">Where the move goes.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> LinearStateBlocks(ILinearStatePort linear) => [new LinearMoveStateBlock(linear)];

    /// <summary>The 'meta_gate_run' block (D12): a pull request's local gate handed to the aw-meta team that gates the repo.</summary>
    /// <param name="gates">Where the block reaches aw-meta.</param>
    /// <returns>The block.</returns>
    public static IReadOnlyList<IGraphBlock> MetaGateBlocks(IMetaGatePort gates) => [new MetaGateRunBlock(gates)];

    /// <summary>The deterministic gate and timer blocks: invariant_gate (assertions on a command's output), command_gate (one command, once, behind a yes when risky) and schedule_once (one durable timer).</summary>
    /// <param name="commands">Where 'command_gate' runs its command (fenced by <see cref="GraphFence.CommandGate"/> during test runs).</param>
    /// <param name="devices">Looks up the paired device that approved a high-risk command; read-only, so no fence.</param>
    /// <param name="clock">The clock 'schedule_once' reads.</param>
    /// <returns>The three blocks.</returns>
    public static IReadOnlyList<IGraphBlock> GateBlocks(ICommandGatePort commands, Remote.IOwnerDevices devices, TimeProvider clock) =>
        [new InvariantGateBlock(), new CommandGateBlock(commands, devices), new ScheduleOnceBlock(clock)];

    /// <summary>Finds the block of a type.</summary>
    /// <param name="type">The type name, such as 'condition'.</param>
    /// <returns>The block, or null when this build has no such block.</returns>
    public IGraphBlock? Find(string type) => _blocks.GetValueOrDefault(type);
}

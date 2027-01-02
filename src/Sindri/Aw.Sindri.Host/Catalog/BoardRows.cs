using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Features.FocusRexSession;
using Aw.Sindri.Features.Instructions;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Features.SessionChat;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The boards' writes. Make a board (issue 5044): Desk class like the item writes, but an agent session may run it too (SessionOk), as it may make a memory: a new board removes
/// and changes nothing. It reads the views (the name check), so it waits for them. The reads (list, show) are queries and have no row. Open in Rex (boards spec D6; Desk class;
/// the service refuses a caller that isn't the owner, SND-AUTH-002, OwnerCaller) and agent_bind (Desk class with SessionOk: a session binds itself, and only itself).
/// The card writes (add or update, link, reopen; issue 5247; hands-off and move, boards spec REQ-9; remove and restore) have human/agent parity (SessionOk: true) while background automation stays behind ICardAutomationGate. One exception: a card's own agent may not remove it (the service refuses, SND-AUTH-002).
/// </summary>
internal static class BoardRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("CreateBoard"), typeof(CreateBoardRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards", ShellRows.Form("sindri board create <name> [--repo <repo>] [--project <key>] [--assigned-to-me] [--columns <names>]"), "ready", SessionOk: true),
        new(ActionId.From("SyncBoardLinear"), typeof(SyncBoardLinearRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards/{board}/sync-linear", ShellRows.Form("sindri board sync <board> [--json] [--no-start]"), "ready", SessionOk: true),
        new(ActionId.From("SetBoardAssignee"), typeof(SetBoardAssigneeRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards/{board}/assignee", ShellRows.Form("sindri board assign <board> [--json] [--no-start]"), "ready", SessionOk: true),
        Card("SaveBoardBinding", typeof(SaveBoardBindingRequest), "/sindri/boards/{board}/bindings",
            "sindri board binding save <board> --column <column> --event <event> [--workflow <slug>] [--outcome <column>]"
            + " [--memory <name>] [--memory-limit <n>] [--clear-memory]"),
        Card("SetBoardBindingState", typeof(SetBoardBindingStateRequest), "/sindri/boards/{board}/bindings/{binding}/state", "sindri board binding state <board> <binding> [--paused] [--disabled]"),
        Card("SetBoardSettings", typeof(SetBoardSettingsRequest), "/sindri/boards/{board}/settings",
            "sindri board settings <board> [--auto-move <enabled>] [--max-agents <n>] "
            + "[--auto-merge-proven <enabled>] [--require-sweeps <enabled>] [--require-live-app-pack <enabled>]"
            + " [--proof-runner-mode <mode>] [--proof-runner-timeout <seconds>] [--proof-runner-subjective <enabled>]"
            + " [--proof-default-policy <policy>] [--benchmark-samples <n>] [--benchmark-noise-floor <percent>] [--proof-runner-env <name>]"
            + " [--json] [--no-start] [--proof-runner-cmd <program>]"),
        // why OwnerOnly: it turns on the workflow that merges
        new(ActionId.From("EnableBoardProofGate"), typeof(EnableBoardProofGateRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards/{board}/proof-gate", ShellRows.Form("sindri board enable-proof-gate <board> [--auto-merge-proven] [--require-sweeps] "
                + "[--require-live-app-pack] [--proof-runner-mode <mode>] [--json] [--no-start] [--proof-runner-cmd <program>]"), "cli-only:owner")
        { OwnerOnly = true },
        new(ActionId.From("ArchiveBoard"), typeof(ArchiveBoardRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: true, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards/{board}/archive", ShellRows.Form("sindri board archive <board> [--restore] [--json] [--no-start]"), "ready", SessionOk: true),
        Card("UpsertBoardCard", typeof(UpsertBoardCardRequest), "/sindri/board-cards", "sindri board card add <board> --title <text> [--linear-issue <id>] [--key <issueKey>] [--workspace <name>] [--local-key <key>] [--column <column>]"),
        Card("LinkBoardCard", typeof(LinkBoardCardRequest), "/sindri/board-cards/link", "sindri board card link <card> [--pr <pr>] [--run <id>] [--session <id>] [--branch <branch>] [--evidence <ref>] [--primary] [--from <text>] [--version <n>]"),
        Card("ReopenBoardCard", typeof(ReopenBoardCardRequest), "/sindri/board-cards/reopen", "sindri board card reopen <card> --reason <text> [--revert-pr <pr>] [--version <n>]"),
        Card("ArchiveBoardCard:remove", typeof(ArchiveBoardCardRequest), "/sindri/board-cards/archive", "sindri board card remove <card> [--version <n>]") with { Variant = "remove" },
        Card("ArchiveBoardCard:restore", typeof(ArchiveBoardCardRequest), "/sindri/board-cards/archive", "sindri board card restore <card> [--version <n>]") with { Variant = "restore" },
        Card("SetBoardCardDetails", typeof(SetBoardCardDetailsRequest), "/sindri/board-cards/details", "sindri board card details <card> [--notes <text>] [--priority <p>] [--due <date>] [--labels <text>]"),
        Card("SetBoardCardHandsOff", typeof(SetBoardCardHandsOffRequest), "/sindri/board-cards/hands-off", "sindri board card hands-off <card> [--on] [--off] [--version <n>]"),
        Card("FreezeProofCheck", typeof(FreezeProofCheckRequest), "/sindri/board-cards/proof-check", "sindri board card proof-check <card> --file <path>"),
        JobRows.Job("ProveFix", typeof(ProveFixRequest), "/sindri/board-cards/prove", "sindri board card prove <card> [--old <commit>]") with { SessionOk = true },
        // why not SessionOk: an agent must not make the proof that merges its own work
        JobRows.Job("RunBoardProof", typeof(RunBoardProofRequest), "/sindri/board-cards/proof-run", "sindri board card proof-run <card> --head <sha>")
            with
            {
                OwnerOnly = true,
                Ui = "cli-only:owner",
            },
        new(ActionId.From("IngestProofPack"), typeof(IngestProofPackRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/board-cards/proof-ingest",
            ShellRows.Form("sindri board card proof-ingest <card> --pack <path> [--owner-attest]"),
            "cli-only:owner") { OwnerOnly = true },
        new(ActionId.From("SetCardProofPolicy"), typeof(SetCardProofPolicyRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/board-cards/proof-policy",
            ShellRows.Form("sindri board card proof-policy <card> --mode <mode> [--head <sha>] [--reason <text>]"),
            "cli-only:owner") { OwnerOnly = true },
        new(ActionId.From("AcceptProofBaseline"), typeof(AcceptProofBaselineRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/board-cards/{card}/proof/accept-baseline",
            ShellRows.Form("sindri board card proof-accept-baseline <card> --head <sha> [--baseline-key <key>] [--accept-all]"),
            "cli-only:owner") { OwnerOnly = true },
        Card("MoveBoardCard", typeof(MoveBoardCardRequest), "/sindri/board-cards/move", "sindri board card move <card> --column <column> [--version <n>]"),
        Card("FinishColumnSkill", typeof(FinishColumnSkillRequest), "/sindri/board-cards/finish-skill", "sindri"),
        Card("ReplyToCard", typeof(ReplyToCardRequest), "/sindri/boards/cards/{card}/reply", "sindri board card reply <card> [--text <text>] [--reply-id <uuid>] [--json]"),
        Card("ReleaseCardReply", typeof(ReleaseCardReplyRequest), "/sindri/boards/cards/{card}/reply/release", "sindri board card reply <card> --release <uuid> [--json]"),
        new(ActionId.From("SetStandingInstructions"), typeof(SetStandingInstructionsRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/instructions", ShellRows.Form("sindri instructions set [--board <id>] [--text <text>] [--stdin]"), "pending:W5") { OwnerOnly = true },
        new(ActionId.From("SetBoardMergePermission"), typeof(SetBoardMergePermissionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/boards/{board}/merge-permission", ShellRows.Form("sindri board merge-permission <board> <permission>"), "pending:W11") { OwnerOnly = true },
        new(ActionId.From("SetCardMergePermission"), typeof(SetCardMergePermissionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/board-cards/merge-permission", ShellRows.Form("sindri board card merge-permission <card> <permission>"), "pending:W11") { OwnerOnly = true },
        // why no grant for a service: 'board_card_merge' merges in this process, behind its own checks (WorkflowBoardCardMerger)
        new(ActionId.From("MergeCard"), typeof(MergeCardRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: true, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/board-cards/merge",
            ShellRows.Form("sindri board card merge <card> --head <sha> [--json] [--no-start]"), "ready") { OwnerOnly = true },
        new(ActionId.From("AnswerForOwner"), typeof(AnswerForOwnerRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/board-cards/answer", ShellRows.Form("sindri board card answer <card> --question <id> --choice <choice> --words <text>"), "pending:W9", SessionOk: true),
        new(ActionId.From("ApplyBoardDefinition"), typeof(ApplyBoardDefinitionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/boards/{board}/definition", ShellRows.Form("sindri board definition apply <definition> --board <board>"), "pending:W3", SessionOk: true),
        new(ActionId.From("FocusRexSession"), typeof(FocusRexSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/rex/focus", ShellRows.Form("sindri session focus-rex <block> [--json] [--no-start]"), "ready"),
        new(ActionId.From("BindAgent"), typeof(BindAgentRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/agents/bind", ShellRows.Form("sindri session bind [--issue <key>] [--pr <pr>] [--card <id>] [--rex-block <id>] [--json] [--no-start]"), "ready", SessionOk: true),
        new(ActionId.From("RestartMate"), typeof(RestartMateRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/mate/restart", ShellRows.Form("sindri mate restart [--fresh] [--json] [--no-start]"), "ready", SessionOk: true),
        new(ActionId.From("SwitchMate"), typeof(SwitchMateRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/mate/switch", ShellRows.Form("sindri mate switch [<agent>] [--model <id>] [--effort <effort>] [--json] [--no-start]"), "pending:L25") { OwnerOnly = true },
        new(ActionId.From("MessageMate"), typeof(MessageMateRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/mate/messages", ShellRows.Form("sindri mate say <text> [--json]"), "ready"),
        new(ActionId.From("MessageSession"), typeof(MessageSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/sessions/{provider}/{id}/messages", ShellRows.Form("sindri agents say <ref> <text> [--json]"), "pending:SessionChat") { OwnerOnly = true },
        new(ActionId.From("AskMate"), typeof(AskMateRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/mate/asks", ShellRows.Form("sindri mate ask <card> <question> [--json]"), "ready", SessionOk: true),
        new(ActionId.From("AnswerMateAsk"), typeof(AnswerMateAskRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/mate/asks/{id}/answer", ShellRows.Form("sindri mate answer <id> <answer> [--json]"), "ready"),
        new(ActionId.From("SyncRexWall"), typeof(SyncRexWallRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards/{board}/wall", ShellRows.Form("sindri board wall <board> [--rebuild] [--json] [--no-start]"), "ready"),
        new(ActionId.From("RestoreRexWall"), typeof(RestoreRexWallRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/boards/{board}/wall/restore", ShellRows.Form("sindri board wall <board> --restore [--json] [--no-start]"), "ready"),
    ];

    // the card writes: desk class with SessionOk so authenticated agent sessions have full parity with the owner; each reads the card through the views
    private static CommandRow Card(string action, Type request, string route, string cli) =>
        new(ActionId.From(action), request, Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", route, ShellRows.Form(cli), "ready", SessionOk: true);
}

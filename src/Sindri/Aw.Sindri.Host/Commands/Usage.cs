namespace Aw.Sindri.Host.Commands;

/// <summary>The usage text: one line per verb, then the exit codes.</summary>
internal static class Usage
{
    private static readonly string[] _verbs =
    [
        // ---- one line per verb ----
        "usage: sindri [--headless]           start the control plane if it isn't running, then print its summary",
        "       sindri serve                  run the control plane in the foreground (what 'sindri' starts; launchd target)",
        "       sindri status [--json]        the running control plane's status (exit 1 when it isn't running)",
        "       sindri status --follow [--json]   the status again each time it changes, until Ctrl-C (exit 0), or 1 when Sindri isn't running or stops",
        "       sindri stop [--agents]        stop it and release the host lease; the agent sessions keep running and the next start watches them again (a "
            + "sandboxed one ends); --agents ends them all",
        "       sindri restart [--wait] [--timeout 30m]   stop serve and start the installed build (a person or an agent session); with runs open it exits 1 "
            + "naming each (SND-SETUP-009), --wait waits for them; exit 0 restarted, 1 runs open, a timeout or serve didn't come back (SND-SETUP-012), 2 "
            + "refused",
        "       sindri profile validate [--json]",
        "       sindri profile init [--json]   write the default profile when none exists (no repos yet: add one with 'repo add'); refuses when one exists "
            + "(exit 2); runs without the control plane",
        "       sindri profile set <key> <value> [--json]   set one scalar key of the live profile in place (dotted key, such as "
            + "context.models.labeling.pick): comments and order stay, the edited file is checked before it is written, and the edit is live at once; runs "
            + "without the control plane",
        "       sindri scrub [--staged | --pushed <sha>[:<remote sha>]... | --install-pre-commit [--repo PATH] [--bin PATH]]   redact standard input; "
            + "--staged scans the staged diff's added lines (exit 1, SND-SCRUB-002, on a finding); --pushed scans the added lines of every commit a push of "
            + "<sha> would send, one commit at a time (exit 1, SND-SCRUB-007, on a finding; exit 2, SND-SCRUB-008, when a commit can't be read); "
            + "--install-pre-commit writes the pre-commit hook that runs it; runs without the control plane",
        "       sindri self-heal draft [--json]   Tier 2 of scripts/sindri-self-heal.sh: the failure on standard input, scrubbed (Aw.Redaction), to a local "
            + "draft $AW_STATE_DIR/self-heal/drafts/<sha256>.md, one file per failure and never posted; none for an expected refusal such as SND-AUTH-002; "
            + "runs without the control plane (exit 0, 2 empty input, SND-HEAL-001 or usage)",
        "       sindri profile approve [<hash>]   removed (edits apply on save): prints that line and exits 0",
        "       sindri views rebuild [--no-start]   replay the ledger into the views (the fix when they stall); starts the control plane unless --no-start",
        "       sindri queue [--json] [--no-start]   the queue's groups, one line per item; exit 1 while the views rebuild or stall; starts the control plane "
            + "unless --no-start",
        "       sindri instructions show [--board <id>] [--json] | instructions set [--board <id>] (--text <text> | --stdin) [--json]   your standing "
            + "instructions for every agent, or one board's (4,000 characters; an empty text removes it); only you can set them, and they grant no permission;"
            + " a board's text is stored and reaches no agent yet",
        "       sindri digest [--json] [--fence | --no-fence]   the newest daily digest (what failed, recovered or still needs an answer, with a link per "
            + "line) and when the next one is due; off until 'sindri profile set digest.enabled true'; never starts the control plane; exit 0 ok, 1 not "
            + "running, 2 refused",
        "       sindri mate status [--json] [--no-start] | mate restart [--fresh] [--json] [--no-start] | mate switch [<agent>] [--model <id>] [--effort "
            + "<effort>] [--json] [--no-start]   the Centralized Mate, a read-only coordinator agent in its own tmux session (snd-mate) that reaches Sindri "
            + "only through its forwarder: 'status' never starts the control plane, 'restart' starts or replaces the Mate on its last conversation "
            + "('--fresh': a new one); exit 0 ok, 1 not running or the Mate could not start, 2 refused",
        "       sindri mate say <text> [--json]   type one message of yours into the running Mate's conversation, once; an agent session is refused, and it "
            + "never starts the control plane; exit 0 typed, 1 not running, no chat or an uncertain send, 2 refused or invalid",
        "       sindri mate ask <card> <question> [--id <id>] [--json] | mate answer <id> <answer> [--json]   a card's agent asks the home Mate once, and "
            + "only the Mate or a person answers; neither starts the control plane; exit 0 answered, 1 not running or no answer yet, 2 refused or invalid",
        "       sindri mate watch --until-event [--after CURSOR] [--for DURATION] [--json]   wait for one batch of card, run, PR and pending-question events, "
            + "then exit; --after with the printed cursor acknowledges it; exit 0 a batch, 1 --for passed, 2 usage, 3 a watch already runs, 4 disconnected, 5 "
            + "damaged progress",
        "       sindri workshop show [--repo <r>] [--worktree <path>] [--json]   the steps that start this checkout's app (.agentic-workflow/workshop.json) "
            + "and whether a person approved them; workshop approve <hash>   shows the steps again and asks; a person approves at the keyboard; workshop "
            + "draft [<hash>]   drafts that file from the repo's own files, and with the hash a person writes it; workshop start [--no-wait]   starts the "
            + "approved steps and prints the page's address; workshop status [<run>]   each step, its port and the last lines of one that failed; workshop "
            + "stop <run>   ends all it started; an agent session reads, and a person starts and stops",
        "       sindri proposals [--state proposed|staged|held|published|merged|rejected] [--json] [--fence | --no-fence]   the self-evolution proposals, "
            + "newest change first; titles are model output, fenced as untrusted when stdout isn't a terminal; never starts the control plane",
        "       sindri proposal show <id> [--json] [--fence | --no-fence]   one proposal's text, files, evidence refs and source sessions (never the turns); "
            + "proposal reject <id> [--json]   turns it down for good",
        "       sindri remote status [--json]   whether the remote port is open (it is whenever Sindri runs, unless someone ran remote off), why when it is "
            + "closed, the ssh tunnel command, and the paired devices; never starts the control plane",
        "       sindri remote on | off [--json]   close or reopen the remote port, a second listener on 127.0.0.1 only (AW_SINDRI_REMOTE_PORT, default 7411) "
            + "reached through an ssh tunnel; off holds over restarts, ends every open remote connection and keeps the devices; off: a person or any agent "
            + "session; on: not a sandboxed session (SND-AUTH-002)",
        "       sindri remote pair [--json]   mint a pair code: one device, 5 minutes, a newer code replaces it; a sandboxed session gets SND-AUTH-002; "
            + "remote revoke <device> [--json]   the device stops working and its open connections end now",
        "       sindri serve install-daemon [--remove] [--dry-run]   macOS: a LaunchAgent that starts serve at login and after a crash (--dry-run prints the "
            + "plist and changes nothing); any other system: exit 2, SND-REMOTE-006",
        "       sindri ledger [--after N] [--item X] [--type T] [--max N] [--json] [--no-start]   the audit read: one line per event (a human also sees "
            + "non-public types), then 'next: N' while more remain; starts the control plane unless --no-start",
        "       sindri sandbox explain <path|host|command> [--plan <file>] [--json]   why a path, host or command is allowed or blocked in the sandbox, and "
            + "how the owner can change it; reads only the plan file (--plan or AW_SANDBOX_PLAN), no control plane",
        "       sindri sandbox check [--json]   every reason this machine can't confine a Step, each with its fix, or the Steps a Check again would resume; "
            + "asks the running control plane (exit 0 ready, 1 blocked or not running)",
        "       sindri sandbox show [--plan <file>]   what the sandbox lets a session write, read and reach, then the whole plan; reads only the plan file "
            + "(--plan or AW_SANDBOX_PLAN), no control plane",
        "       sindri sandbox denials [--run <launchId>] [--since <time|30m|6h|2d>] [--json]   what the sandbox blocked, by target and rule, with the fix "
            + "for each; asks the running control plane (exit 1 when it is down)",
        "       sindri sandbox exec <launch|run-area> [--json] [-- <command...>]   run a command (a shell without one) in a fresh sandbox built from that "
            + "launch's plan, as the agent saw it: worktree, ref directories and run directory read-only, a fresh scratch, no launch secret or GitHub token, "
            + "its own egress; an agent session may run it too; exit code is the command's, 2 for usage or a sandbox that can't be made",
        "       sindri sandbox login <claude-code|codex>   sign the agent in to its own home, the one Steps use when sandbox.login.source is separate-login: "
            + "makes the home, installs the toolkit hooks into it, then runs the agent's sign-in on this terminal; an agent session may run it too; exit code "
            + "is the sign-in's, 2 for usage or a refusal",
        "       sindri gateway stdio [--repo <name>] [--surface compact|full]   a stdio MCP server for a provider to register: forwards to /sindri/mcp, "
            + "reconnects across Sindri restarts with bounded backoff, answers SND-GW-002 after 30 s, sends tools/list_changed when the tools change; "
            + "never starts Sindri; stdin ending exits 0",
        "       sindri items [--state <s>] [--repo <r>] [--json] [--no-start]   the item list, the oldest first",
        "       sindri item add <title> [--repo <r>] [--no-start]   create an item: 'ITM-… created (sequence N)'",
        "       sindri handoff send <title> [--source <s>] [--repo <r>] [--branch <b>] [--prompt <text> | --prompt-file <file>] --goal <t> --current-state "
            + "<t> --open-files <t> --next-action <t> --blockers <t> [--offer <id>] [--link <url> | --link <label>=<url>]... [--label <l>]... [--json] "
            + "[--no-start]   hand work to Sindri from this machine: makes an item and keeps the whole prompt, branch, links and labels in its 'item.handoff' "
            + "event (the prompt may be 65,536 characters, the item body keeps 4,000); --source names the sender (default local); 'ITM-… handed off (offer X, "
            + "sequence N)'",
        "       sindri item close <item> [--cancelled] [--version <n>] [--no-start]   close an item (id or tracker key) as done, or cancelled; without "
            + "--version it closes the version it reads first",
        "       sindri projects [--all] [--json] [--no-start]   the Projects page: one line per project (id, state, name, open issues, last activity), then "
            + "the Finished and Hidden folds and when each source last synced; --all lists every finished project; exit 1 while the views rebuild or stall",
        "       sindri linear show <key> [--json] [--fence | --no-fence] [--no-start]   one stored Linear issue with its newest comments; its Linear text is "
            + "fenced when stdout isn't a terminal unless --no-fence",
        "       sindri linear comment <key> <text> [--json] [--no-start]   post a comment on a Linear issue as the owner (a fresh client id each run; the "
            + "issue's team must be a picked one)",
        "       sindri linear reply <key> <comment-id> <text> [--json] [--no-start]   reply in a comment's thread (the comment must be on that issue)",
        "       sindri linear edit <key> [--title <text>] [--description <text>] [--over <code>] [--json] [--no-start]   change only the fields given; a "
            + "field that changed on Linear since it was read is a conflict (exit 1, SND-LINEAR-409 on stderr) and nothing is sent; so is a title or "
            + "description of which Sindri's copy leaves something out: it prints Linear's text and the --over code that replaces exactly that (neither for a "
            + "secret or a withheld part); 'project edit' is unchanged",
        "       sindri linear project create <name> --team <key>... [--description <text>] [--lead <name|id>] [--start <yyyy-MM-dd>] [--target <yyyy-MM-dd>] "
            + "[--client-id <uuid>] [--json] [--no-start]   create a project in Linear; each team must be a picked one, the lead an active member of one of "
            + "them; when no answer came (SND-LINEAR-011, a timeout) retry with the --client-id it names, which never creates it twice",
        "       sindri linear project edit <project> [--name <text>] [--description <text>] [--lead <name|id> | --clear-lead] [--start <yyyy-MM-dd> | "
            + "--clear-start] [--target <yyyy-MM-dd> | --clear-target] [--json] [--no-start]   change only the fields given, in Linear; the project is read "
            + "live from Linear first and every field given is compared with that value, so a field somebody changed in Linear between that read and Sindri's "
            + "check is SND-LINEAR-409 and exit 1, and nothing is sent (a change in the moment between the check and the write is not seen); <project> is a "
            + "linear:project/<id> key, a Linear project url or the Linear id; 'project edit' is unchanged",
        "       sindri linear project update <project> <text> --health <on-track|at-risk|off-track> [--client-id <uuid>] [--json] [--no-start]   post a "
            + "status update on a Linear project; when no answer came (SND-LINEAR-011, a timeout) retry with the --client-id it names, which never posts it "
            + "twice",
        "       sindri board list [--json] [--fence | --no-fence] [--no-start]   the boards, one line each (id, name, columns, repo); names are fenced when "
            + "stdout isn't a terminal unless --no-fence",
        "       sindri board create <name> [--repo <repo>] [--project <key>] [--assigned-to-me] [--columns <names>] [--json] [--no-start]   make a board with "
            + "the default columns (Backlog, To Do, In Progress, Drafts, In Review, Done) or comma-separated custom columns (2 to 12); --repo is a repo of "
            + "the profile, by its profile name or owner/name, whose open PRs the board reads (none: every synced repo); a name another board of that repo "
            + "has is SND-BOARD-409; an agent session may run it. Each profile repo gets a default board the first time the boards are read",
        "       sindri board assign <board> [--json] [--no-start]   opt a manual board in to the open Linear issues assigned to the connected user (cards and "
            + "links are kept), then a sync; sindri board sync <board> refreshes it; reads Linear only; an agent session may run it",
        "       sindri board card add <board> --title <text> [--linear-issue <id>] [--key <issueKey>] [--workspace <name>] [--local-key <key>] [--column "
            + "<column>] [--json] [--no-start]   add a card, or update the title and key of the card the same work already has: the card's id comes from the "
            + "board and the work (a Linear issue by its id, a uuid or linear:issue/<uuid>, never its key; or --local-key for work with no ticket), so the "
            + "same work sent twice is one card; an update never moves the column, the hands-off flag or a link",
        "       sindri board card link <card> (--pr <owner/name#n> | --run <id> | --session <id> | --branch <owner/name:branch> | --evidence <ref>) "
            + "[--primary] [--from <text>] [--version <n>] [--json] [--no-start]   link a card; --primary makes the PR the card's primary PR and the one it "
            + "replaces stays in the history; what another card holds is refused (exit 2, SND-CARD-001) and shows as a conflict on this card; a stale "
            + "--version is SND-CARD-409",
        "       sindri board card reopen <card> --reason <text> [--revert-pr <owner/name#n>] [--version <n>] [--json] [--no-start]   reopen the same card "
            + "with the reason on it (a card in the board's last column goes back to In Progress); --revert-pr links the PR that reverted the fix and reopens "
            + "the card once per revert",
        "       sindri board card details <card> [--notes <text>] [--priority <p>] [--due <date>] [--labels <text>] [--json] [--no-start]   set the card's "
            + "own fields; a field you leave out stays as it is and an empty text clears it; every value is kept as plain text (notes at most 8000 characters,"
            + " the others 300)",
        "       sindri board card hands-off <card> (--on | --off) [--version <n>] [--json] [--no-start]   take a card out of automation, or put it back: --on "
            + "records the flag, then cancels the card's workflow runs in flight; while it is on, a workflow start bound to the card and an automated move "
            + "are refused (exit 2, SND-BOARD-003); a run it could not cancel is listed and the exit is 1 (run it again); --version refuses a card that "
            + "changed since (SND-CARD-409)",
        "       sindri board card move <card> --column <column> [--version <n>] [--json] [--no-start]   move a card to another column of its board by hand "
            + "(also a hands-off card); it waits for an automated move in flight on that card; a column the board doesn't have is refused",
        "       sindri board card remove <card> [--version <n>] [--json] [--no-start]   take a card off its board; nothing is deleted (the Linear issue, PR, "
            + "branch, worktree, runs and history stay) and sync does not bring it back; a card with an active run is refused (exit 2, SND-CARD-409), and so "
            + "is the card's own agent (SND-AUTH-002)",
        "       sindri board card restore <card> [--version <n>] [--json] [--no-start]   put a removed card back in its column; it starts nothing; a card "
            + "whose issue is closed or unreadable comes back hands-off",
        "       sindri board card reply <card> (--text <text> | --stdin) [--reply-id <uuid>] [--json] [--no-start]   answer the agent on a card; repeating a "
            + "--reply-id never sends twice; nothing is started or resumed (exit 0 delivered, 3 delivery unknown, 2 refused and nothing sent)",
        "       sindri board card reply <card> --release <uuid> [--json] [--no-start]   free a reply destination that an unknown delivery blocks, after you "
            + "checked the conversation",
        "       sindri board card show <card> [--json] [--fence | --no-fence] [--no-start]   one card: its source, primary PR, open link conflicts, every PR, "
            + "run, session, branch and piece of evidence it ever had, and its history (an agent session may run it)",
        "       sindri board card proof-check <card> --file <path> [--json] [--no-start]   hand in the check that shows the card's fault: a ui-evidence run "
            + "script; another script starts over\n" +
        "       sindri board card prove <card> [--old <commit>] [--json] [--no-start]   run the check 3 times on the old commit and 3 times on the card's "
            + "commit, as a job\n" +
        "       sindri board card proof <card> [--json] [--no-start]   the newest verdict; exit 0 only for a fixed one that still belongs to the card's "
            + "commit and check\n" +
        "       sindri board card wake (<card> | --pr <owner/name#n>) (--text <text> | --stdin) [--repo <repo>] [--agent <claude-code|codex|antigravity> "
            + "[--seat <n>]] [--request-id <uuid>] [--json] [--no-start]  |  board card wake --cancel <uuid>  |  board card agent <card> [--json]   send text "
            + "to the agent of a card: an agent that runs, a workflow step's too, gets it now or when its turn ends, and repeating a --request-id never sends "
            + "twice; take a waiting message back; read who sits there (exit 0 delivered or waiting, 3 delivery unknown, 2 refused and nothing sent; on a "
            + "card where no agent runs the ended one is resumed or the card's first agent starts, --repo names its repo when the card has none and --agent "
            + "the agent a person chooses for it; SND-WAKE-099 is a case that is not built)",
        "       sindri " + CardProofRunVerbs.Usage
            + "   the owner's proof verbs: run the board's own proof command on the card's live head, as a job; record a pack made elsewhere; merge the "
            + "card's PR at that whole commit, which must still be its live head",
        "       sindri " + CardProofPolicyVerbs.Usage
            + "   what the card's proof has to show (the owner's only; an exemption is for one commit and needs a reason), and which new pictures of its "
            + "screens are the ones to compare with from now on",
        "       sindri session links [--json] [--fence | --no-fence] [--no-start]   every session tied to a card, issue or PR, newest first (session wrap and "
            + "the other session verbs are unchanged)",
        "       sindri session focus-rex <block> [--json] [--no-start]   ask the Rex app to focus a block (an agent session may run it; exit 0 focused, 1 not "
            + "running, 2 refused or invalid: SND-BOARD-005 when Rex can't, then use the card's Peek terminal)",
        "       sindri session bind [--issue <key>] [--pr <pr>] [--card <id>] [--rex-block <id>] [--json] [--no-start]   tie the calling session to an issue, "
            + "a PR or a board card (at least one; self-only; a session Sindri did not start passes its own $REX_BLOCK; exit 0 bound, 1 not running, 2 "
            + "refused or invalid)",
        "       sindri gateway token [--json] [--no-start]   mint a one-hour bearer token for /sindri/gateway/mcp, scoped to the profiled repo that holds the "
            + "current directory (a person or an agent session; SND-GATEWAY-001 while harness.gateway.enabled is off, SND-GATEWAY-002 outside every profiled "
            + "repo)",
        "       sindri board show <board> [--finished <n>] [--json] [--fence | --no-fence] [--no-start]   one board: each column's cards, the open PRs no card "
            + "holds as PR-only cards, and the 'PRs left behind' count (exit 1 while the views stall or rebuild)",
        "       sindri " + BoardNumbersVerb.Usage
            + "   one board's numbers for a period (default 7d): finished cards, rescues by hand, waits, steps run again; --public prints no name or title",
        "       sindri " + BoardOutcomesVerb.Usage
            + "   what each card on the board proved, before -> after (exit 0 only when every card is proven or exempt)",
        "       sindri " + BoardSettingsVerb.Usage
            + "   set what the board does by itself; --proof-runner-cmd takes every word after it, "
                + "so it comes last, and without it the board keeps its command",
        "       sindri " + BoardProofGateVerb.Usage
            + "   make the board's proof workflows, add the 'Proof Gate' column and bind the columns that have no rule; "
            + "only you can run it, and it is safe to run again",
        "       sindri board wall <board> [--rebuild] [--json] [--no-start]   sync the board's live tmux panes horizontally into a dedicated Rex Wall session "
            + "(<board>-wall) via `rex split --split=right --ratio round(100*remaining/(remaining+1))`; external non-tmux Rex blocks are focused separately "
            + "with SND-BOARD-006 (exit 0 synced, 1 not running or SND-BOARD-005, 2 refused or invalid)",
        "       sindri board wall <board> --restore [--json] [--no-start]   put the windows a Rex Wall sync moved out of other Rex sessions back in their "
            + "original sessions, from the origins the sync recorded before it moved them; a block that can't go back is listed and stays recorded (exit 0 "
            + "all back, 1 some stayed or not running, 2 refused or invalid)",
        "       sindri project show <project> [--json] [--no-start]   one project in full, with its links and version (a prj_ id, a linear:project/<id> key "
            + "or a Linear project url)",
        "       sindri project add [--linear <key>] [--name <text>] [--link <url> | --link <label>=<url>]... [--branch <owner/name:branch>]... "
            + "[--branch-prefix <owner/name:prefix>]... [--item <id>]... [--state <state>] [--notes <text>] [--target <day>] [--json] [--no-start]   put a "
            + "Linear project (by its linear:project/<id> key) or a hand-made one (by name) on the Projects page: 'prj_… attached: <name> (sequence N)'; "
            + "--state is backlog, planned, in-progress, paused, done or canceled; --target is today, tomorrow, a weekday (mon..sun), next fri, Dec 5, MM-dd "
            + "or yyyy-MM-dd, as todo --due reads it; a --link to github.com/<owner>/<repo>/tree/<branch> makes that branch's PRs count for the project's "
            + "health, and github.com/<owner>/<repo>/branches/all?query=<prefix> (GitHub's branch search) does the same for every branch named the prefix or "
            + "under prefix/; --branch and --branch-prefix name a branch or a prefix directly with no link (owner/name:branch, at most 20 of each), and "
            + "--item names a work item by its ITM- id so it counts in the project's item totals with no PR link (at most 20)",
        "       sindri project edit <project> [--version <n>] [--name <text>] [--link <url> | --link <label>=<url>]... [--branch <owner/name:branch>]... "
            + "[--branch-prefix <owner/name:prefix>]... [--clear-branches] [--item <id>]... [--clear-items] [--state <state> | --clear-state] [--notes <text> "
            + "| --clear-notes] [--target <day> | --clear-target] [--json] [--no-start]   change a project by its prj_ id, at the version `sindri projects` "
            + "shows (read for you when --version is left out); --link, --branch, --branch-prefix and --item each replace their whole list (--clear-branches "
            + "and --clear-items empty it); a Linear project you lead (linear:project/<id>) takes --notes, --clear-notes, --branch, --branch-prefix, --item, "
            + "--clear-branches and --clear-items here, and everything else in Linear",
        "       sindri project remove <project> [--version <n>] [--json] [--no-start]   take a project off the page (its prj_ id and version)",
        "       sindri project hide <project> [--version <n>] [--json] [--no-start]   hide a Linear project you lead (its linear:project/<id> key and hide "
            + "version, 0 when never hidden)",
        "       sindri project unhide <project> [--version <n>] [--json] [--no-start]   show a hidden Linear project again",
        "       sindri todos [--done | --all] [--json] [--fence | --no-fence] [--no-start]   your todos: one line per todo (id, due day or -, text, links); "
            + "--all adds a state column and the removed ones; text is fenced when stdout isn't a terminal unless --no-fence; exit 1 while the views rebuild "
            + "or stall",
        "       sindri todo show <id> [--json] [--no-start]   one todo: who added and last changed it, and for a todo changed in both places the two versions;"
            + " <id> is a full id or a unique prefix (td_01jc5a)",
        "       sindri todo add <text> [--due <day>] [--link <ref>]... [--client-id <id>] [--json] [--no-start]   add a todo: 'td_… added (due Fri "
            + "2026-11-13)'; a trailing day word in the text (today, tomorrow, fri, 11-10, 2026-11-10) is the due day; --link is an item id, owner/repo#n, a "
            + "Linear key or a workflow address",
        "       sindri todo edit <id> [--text <text>] [--due <day> | --no-due] [--link <ref>]... [--no-links] [--version <n>] [--json] [--no-start]   change "
            + "a todo (open ones by id prefix); --link given at all replaces the whole list; without --version it changes the version it reads first (last "
            + "writer wins)",
        "       sindri todo done|reopen|remove|restore <id> [--version <n>] [--json] [--no-start]   check off an open todo, reopen a done one, remove an open "
            + "one (soft: 'td_… removed (sindri todo restore td_…)') or bring a removed one back",
        "       sindri todo keep <id> sindri|obsidian [--json] [--no-start]   pick a side of a todo changed in Sindri and in Obsidian: 'td_… kept Obsidian's "
            + "version; written to the note in 10 s' (an open pick can be undone in the app for 10 s)",
        "       sindri todo note [--json] [--no-start]   the Obsidian todo note's state ('not set' until the note sync ships)",
        "       sindri todo note set <vault> <note> [--json]   set the Obsidian todo note: both fields of todo.obsidian in the live profile in one checked "
            + "edit (<vault> is one of context.sources.library.vaults, <note> a .md path inside it); live at once, no approval; runs without the control "
            + "plane; a launched session may run it; exit 0 set or unchanged, 2 SND-TODO-002 or a profile error",
        "       sindri todo note stop [--json]   stop syncing: remove todo.obsidian from the live profile (comments and order stay); the note stays as it is; "
            + "exit 0 removed or unchanged",
        "       sindri todo note import [--expect <n>] [--dry-run] [--json] [--no-start]   adopt the note's open top-level - [ ] lines as todos (REQ-E6): "
            + "--dry-run counts them and prints the --expect to pass, writes nothing; --expect <n> imports only when the note still has n importable lines "
            + "(SND-TODO-409 otherwise); needs todo.obsidian to be set (SND-TODO-002), a note with none to import is SND-TODO-008; a launched session may run "
            + "it; exit 0 ok, 1 control plane down, 2 refused",
        "       sindri connections [--json] [--no-start]   the connections (name, kind, status) and why one is not connected; the same as 'connection list'",
        "       sindri connection add <service:label> [--preset <p>] [--kind <oauth|mcp|rest|cli>] [--client-id <id>] [--client-secret-env <NAME>] [--key-env "
            + "<NAME>] [--url <address>] [--scope <s>]... [--json] [--no-start]   add a connection: with no --kind, --preset github, linear or slack stores a "
            + "key (an API key or personal access token read from this shell's variable NAME given by --key-env; add --kind oauth for a browser sign-in with "
            + "your own OAuth app) and google or spotify signs in through the browser; an oauth one prints the consent URL, opens the browser and waits up to "
            + "5 minutes for the callback; a rest or cli one stores the key read from this shell's variable NAME; an mcp one needs --url and takes --key-env "
            + "or, without a key, signs in through the server's own page (the secret goes to the OS keychain, never the profile or the ledger)",
        "       sindri connection show <service:label> [--json] [--no-start]   one connection: kind, preset, status and its reason, whether a secret is "
            + "stored; never the token",
        "       sindri connection signin <service:label> [--json] [--no-start]   sign a stored oauth or mcp connection in again (a lapsed refresh, a revoked "
            + "grant): prints the consent URL, opens the browser and waits up to 5 minutes; the connection keeps its name and settings; a key-based one is "
            + "SND-CONN-011",
        "       sindri connection set-key <service:label> --key-env <NAME> [--json] [--no-start]   give a stored key connection (rest, cli, or an mcp one "
            + "added with --key-env) a new key without removing it: the key is read from this shell's variable NAME, checked with its service like a new one "
            + "(SND-CONN-018 refused, -019 not reached, -020 rate limited), and replaces the old key only when it passes; a refused key leaves the old key "
            + "and the row as they were; an oauth connection, or an mcp one that signed in through its server, is refused (use signin)",
        "       sindri connection test <service:label> [--json] [--no-start]   call the provider's probe URL with the stored credential; exit 1 when it is "
            + "refused",
        "       sindri connection rename <service:label> <label> [--json] [--no-start]   change the label only (slack:old -> slack:new); the stored secret "
            + "moves with it; a taken name is SND-CONN-010, an unknown one SND-CONN-001",
        "       sindri connection remove <service:label> [--json] [--no-start]   delete the connection and its stored secret",
        "       sindri open <item> [--agent <id>] [--attach | --resume] [--version <n>] [--no-wait] [--json] [--no-start]   open the item's agent session "
            + "(claude-code, codex, cursor or an added agent): asks for a launch, waits for the launcher's answer (up to 35 s) and prints how the viewer "
            + "fared, and the attach command when no window opened; exit 0 started, 1 not running or no answer yet, 2 refused or failed",
        "       sindri request <kind> [--item <item>] <text> [--json] [--no-start]   file a request (rescope, add-task, note or handback), about an item or "
            + "none: 'REQ-… filed; DEC-… waits for a decision'; it is a session's verb",
        "       sindri requests [--state <s>] [--item <item>] [--json] [--no-start]   the requests, newest first, with their text; exit 1 while the views "
            + "rebuild or stall",
        "       sindri decisions [--pending | --decided] [--item <item>] [--json] [--no-start]   the decisions: pending oldest first, decided newest first, "
            + "each with its question and the command that decides it; exit 1 while the views rebuild or stall",
        "       sindri decide <decisionId> <choice> [--note <note>] [--json] [--no-start]   settle a decision (accept or decline)",
        "       sindri needs-you [--json] [--no-start]   what needs a human: decisions, failures, a drifted profile, each with the command that does it; exit "
            + "1 while the views rebuild or stall",
        "       sindri services [--json] [--no-start]   each background service: cadence, paused, last run and next slot, and a running job; exit 1 while the "
            + "views rebuild or stall; starts the control plane unless --no-start",
        "       sindri services run <name> [--detach] [--json] [--no-start]   run a service now as a job and follow it (Ctrl-C cancels the job, a second "
            + "Ctrl-C leaves); --detach prints the job id and returns; exit 0 succeeded, 1 failed, cancelled or Sindri stopped, 2 refused or invalid",
        "       sindri services pause|resume <name> [--no-start]   stop or restart a service's scheduled runs",
        "       sindri index embed [--detach] [--json] [--no-start]   embed the indexed records that have no meaning vector yet, now, as 'services run "
            + "index-embed' does and follows it the same way",
        "       sindri index embed pause|resume [--no-start]   stop or restart the index-embed service's scheduled runs (the same as 'services pause|resume "
            + "index-embed')",
        "       sindri index sync [<source>] [--detach] [--json] [--no-start]   pull new records now: runs the 'index-sync' service as a job and follows it "
            + "as 'services run' does (every feed ticks; a named source must be one of the feeds); exit 0 succeeded, 1 failed or Sindri stopped, 2 refused or "
            + "invalid",
        "       sindri index duplicates --repo <path> [--base <ref>] [--head <ref>] [--json]   the code index's duplicate check, in process (never starts "
            + "serve, no model): the symbols the branch adds or mostly rewrites (from the merge base of --base, default origin/HEAD or main, to --head, "
            + "default HEAD; 25+ tokens, generated files skipped) against the repo's index by normalized shape; one finding per repeated symbol with its "
            + "severity; exit 0 checked (clean or findings), 3 not indexed (the repo isn't in the profile or has no index yet), 2 error",
        "       sindri library sync [--detach] [--json] [--no-start]   read the design-doc library's folders now: ticks the 'library' record source as a job "
            + "(same as 'sindri index sync library'; the profile needs a 'context:' section); exit 0 succeeded, 1 failed or Sindri stopped, 2 refused or "
            + "invalid",
        "       sindri library list [--errors|--near-misses] [--json]   the design-doc library: how many docs, which have errors (file, rule, the fix), the "
            + "files that look like design docs but aren't read, and any library folder that can't be read; --errors or --near-misses prints only that part; "
            + "never starts Sindri; exit 0 ok, 1 Sindri stopped, 2 invalid",
        "       sindri library show <doc> [--json]   one design doc by its id: kind, status, title, file, root and scope, and its errors (SND-LIB-404 when "
            + "none; with two scopes sharing an id, the doc at the lowest path); never starts Sindri; exit 0 ok, 1 Sindri stopped, 2 not found or invalid",
        "       sindri library validate <path|dir> [--root <name>] [--json]   check a file or folder of design docs against the convention here, without "
            + "Sindri running; --root names the scope the docs share (default 'local'); exit 0 no findings, 1 findings, 2 invalid ('--pr-body', '--repo' and "
            + "'--docs' are not yet)",
        "       sindri index status [--json]   each record source: where its sync stands (not started, syncing the recent window, usable, complete), its last "
            + "tick and the code it ended with; reads the running control plane and never starts it; exit 1 while a source ended with a code or Sindri isn't "
            + "running",
        "       sindri index purge <source>   at a terminal: shows what the source holds (records, chunks, vectors) and deletes it after you type yes; a sync "
            + "refills only what the source still has; an agent session may run it from a terminal too",
        "       sindri jobs [--state <s>] [--kind <k>] [--json] [--no-start]   the jobs, newest first (states: running, succeeded, failed, cancelled); exit 1 "
            + "while the views rebuild or stall",
        "       sindri jobs show <jobId> [--json] [--no-start]   one job: who started it, its last 200 lines, how it ended and the command that cancels it",
        "       sindri jobs cancel <jobId> [--no-start]   cancel a running job (SND-JOB-409 when it already ended)",
        "       sindri jobs resume <jobId> [--no-start]   wake a job paused because every model harness hit its usage limit and walk its harnesses again from "
            + "the first (SND-JOB-003 when it isn't paused for that); exit 2 when it isn't",
        "       sindri launch init [--viewer <name>] [--force] [--stdout]   detect this box's terminal and write launcher.json (0600); a file that exists is "
            + "refused without --force (exit 1); --stdout writes nothing",
        "       sindri launch probe [--detach] [--json]   check the launch targets again (the Check again control): a job on the running control plane that "
            + "records launch.probed when what it found changed; follows the job as 'services run' does",
        "       sindri launch show [<id>] [--json]   the merged agent catalog: source, resolved bin, argvHash, whether Steps may run it (SL8) and the profile "
            + "line that approves an entry that will park",
        "       sindri launch picks [--item X] [--json]   the model each agent run was given and why, oldest first: item, step ('.e1' for a retry), agent, "
            + "model, who picked it, the reason, tokens, cost and what Jev's pick cost; read-only, needs the control plane running (exit 1 SND-API-001 when "
            + "it is not)",
        "       sindri agents [--provider <agent>] [--state <s>] [--repo <r>] [--json]   every live agent session on the box: state, repo and host, and the "
            + "recently ended ones; reads the running control plane and never starts it; exit 1 when it isn't running or a source failed",
        "       sindri agents revive <launch> [--json]   bring a lost agent that reports again back to live (Needs you names the launch); a person only, an "
            + "agent session gets SND-AUTH-002; exit 0 live again, 1 not running, 2 refused",
        "       sindri agents show <provider>/<id> [--json]   one session in full: host, lane, launch and, at a terminal, directory and state history "
            + "(SND-SESSION-404 when none)",
        "       sindri agents start --repo <r> --agent claude-code|codex|antigravity|agy "
        + "[--model <id>] [--prompt <text>] [--worktree] [--act-id <id>] [--json]   start a "
            + "one-off agent in tmux on Sindri's own tmux server (a person or an agent session; the control plane must be running); prints the id and the "
            + "attach command; exit 0 started, 1 refused or not running, 2 usage",
        "       sindri agents worktree remove <actId> [--json]   remove the worktree a start made (git worktree remove, never --force; SND-AGENT-018 when it "
            + "has changes)",
        "       sindri worktree create <branch> [--base <ref>] [--reuse-clean] [--repo <r>] [--issue <key>] [--json]   make a tracked worktree of the repo in "
            + "its one worktree root (the branch is checked with git check-ref-format; --base starts it at a commit, a branch or origin/<branch> in place of "
            + "the main branch, and a branch that exists is checked out as it is when the base is its own tip; nothing is fetched; --reuse-clean re-points an "
            + "idle tree of yours (clean, branch merged) to the branch in place of making one, and makes one as usual when none qualifies; starts the control "
            + "plane if it is down; exit 0 ok, 2 invalid or refused, SND-WT-008 an unknown base, SND-WT-005 over the quota)",
        "       sindri worktree list [--repo <r>] [--stale] [--json]   the tracked worktrees (worktreeId, path, branch, reclaimable) and the ones nobody "
            + "tracks (git's and .claude/worktrees); --stale keeps the reclaimable, missing and untracked ones",
        "       sindri worktree remove <worktreeId> [--json]   remove a tracked worktree by id, never a path and never forced (exit 0 removed, 1 SND-WT-004 "
            + "when it has uncommitted, untracked or unpushed work or is a folder without .git that a cut-off remove left, 2 refused)",
        "       sindri worktree sweep [--repo <r>] [--dry-run | --apply] [--json]   list (default) or remove the tracked worktrees that are clean and merged "
            + "into main, and the finished ones launches made in .claude/worktrees; a finished one that stays loses its .NET build output; never forced; one "
            + "with a live session, an open pull request, changes or ignored files worth keeping stays, and an agent session sweeps only the trees it made",
        "       sindri skills [--json]   the skill blocks the control plane loaded: id, version, outcomes and the block.yaml each came from, then a 'not "
            + "loaded' line per block it skipped; reads the running control plane and never starts it (exit 1 when it isn't running)",
        "       sindri setup [--json]   where setting Sindri up stands: one line per step (serve, sources, repo, profile, agent, mcp, map, first-workflow) "
            + "with what is true now; reads the running control plane and never starts it, and changes nothing; with Sindri down it decides serve, repo, "
            + "profile and agent from the profile and says the other four wait for Sindri to run; exit 0 when every step is done or skipped, 3 when every "
            + "other step waits on the person at the keyboard (an agent stops and tells the owner), 1 when one is still to do, running or failed (or Sindri "
            + "isn't running), 2 on an error",
        "       sindri setup --apply [--repo <path>]... [--timeout <duration>] [--json]   do every setup step that needs no human: start Sindri when it is "
            + "down, add each repo named (none named: the ones a scan of your home marks known; SND-SETUP-010 when there is none) and wait for those jobs, "
            + "run the setup pass and wait for it up to --timeout (default 120s; 0 starts it and doesn't wait), then print each repo added, already there or "
            + "failed, the pass and the steps; never signs in, never restarts; --json prints {added, already, failed, serveStarted, setupPass {state, jobId, "
            + "seconds}, steps}; exit 0 every repo added or already there and the pass done, skipped or refused, 1 a repo failed, Sindri didn't start, or the "
            + "pass timed out (SND-SETUP-015) or failed (SND-SETUP-016), 2 usage or SND-SETUP-010",
        "       sindri setup scan [--root DIR] [--depth N] [--json]   look for repos under a folder of your home (default the home, 3 folders deep, at most "
            + "6): one line per main checkout as the walk finds it (its origin's host/owner/name with any user name or token dropped, known when you worked "
            + "on it in GitHub lately, in profile, its worktree count), then the folders looked at and the repos found; skips dot folders, node_modules, bin, "
            + "obj and target, never follows a link, folds a worktree into its main checkout, stops at 500 repos; --json prints the route's NDJSON lines; "
            + "needs the running control plane and never starts it; exit 0 done, 1 Sindri not running, 2 refused (SND-SETUP-008 a root outside your home) or "
            + "invalid",
        "       sindri setup skip accounts|first-workflow [--undo] [--json]   skip a setup step, or undo the skip: sets `setup.skipAccounts` or "
            + "`setup.skipFirstWorkflow` in the profile (the first skip on a box with no profile creates it); a skipped step counts as done; any caller may "
            + "run it; needs the running control plane",
        "       sindri doctor [--dev] [--json]  lease, ledger, views, profile, api, temporal and context checks, and the pinned harness probe; runs without "
            + "the control plane",
        "       sindri doctor --probe [--harness <name>]  this process's agent variables (names only), ancestry and harness version, as JSON",
        "       sindri index connect github   reads a read-only GitHub token at the terminal (not shown), checks it against every repo "
            + "context.sources.github.repos lists, and only then stores it (OS keychain, else an owner-only file) and writes its pointer into the profile; a "
            + "session passes the token with --token-env NAME, a wrong scope saves nothing (SND-INDEX-009, SND-INDEX-010)",
        "       sindri index connect slack    reads a read-only Slack bot token at the terminal (not shown), checks it against every channel "
            + "context.sources.slack.channels lists (never a direct message), and only then stores it (OS keychain, else an owner-only file) and writes its "
            + "pointer into the profile; a session passes the token with --token-env NAME, a wrong scope saves nothing (SND-INDEX-009, SND-INDEX-010, "
            + "SND-INDEX-013)",
        "       sindri index connect linear   reads a read-only Linear API key at the terminal (not shown), checks it can read every team "
            + "context.sources.linear.teams lists (at least one team when none is listed), and only then stores it (OS keychain, else an owner-only file; "
            + "always the file for a loopback fixture url) and writes its pointer into the profile, plus the teams it reads (sorted) when the profile lists "
            + "none; a session passes the token with --token-env NAME, a refused key or a team it cannot read saves nothing (SND-INDEX-009, SND-INDEX-010)",
        "       sindri onyx down --purge   needs a terminal: lists and, on your typed yes, deletes what an old `onyx up` left (its labelled containers and "
            + "volumes, its keychain entry, the onyx/ directory)",
        "       sindri repo status [<path>] [--nudge] [--json]   whether a repo (default: the working directory's, a worktree resolves to its main checkout) "
            + "is in the profile; exit 0 onboarded, 1 not (or no profile, or outside git), 2 error; --nudge prints one line when the repo is not onboarded "
            + "and nothing otherwise, always exits 0; read-only, runs without the control plane",
        "       sindri sandbox learn off [--repo <repo>] [--json]   end network learn mode early for a repo, or every repo without --repo: a tightening, so "
            + "no approval; the next launch plans enforce mode (exit 0 done, 1 not running, 2 refused or invalid)",
        "       sindri mcp register [--repo NAME] [--providers claude,codex,cursor|all] [--apply] [--json] [--transport stdio|http]   the per-repo "
            + "registration of /sindri/mcp for Claude Code, Codex and Cursor (Claude Code alone without --providers; --apply writes them)",
        "       sindri context query <text> [--node K | --item I | --symbol S | --diff BASE..HEAD [--repo R]] [--depth N] [--hops H] [--concept ID] [--budget "
            + "N (ignored)] [--draft | --map-version V] [--limit N] [--offset N] [--json]   cited context from the running control plane; --limit/--offset "
            + "read only that page of ranked records, none = the whole answer (exit 1: not running, unknown anchor, refused)",
        "       sindri context show <key> [--json]   one map node (a key, alias or name), its aliases and edges (exit 1: unknown or ambiguous, no map)",
        "       sindri context neighbors <key> [--depth N] [--json]   the nodes within N edges (0-4, default 1) either way",
        "       sindri context path <a> <b> [--json]   the shortest path of at most 8 edges between two nodes",
        "       sindri context eval probes [--file F] [--json]   ask each probe, print precision@5 and citation correctness beside the baseline run (exit 1: "
            + "regressed, SND-CONTEXT-038; exit 2: a probe's query failed, nothing saved)",
        "       sindri context eval map [--json]         node and link precision on your accept/reject decisions, and the unmapped rate",
        "       sindri context eval purge [--all]        delete eval reports and the as-of map cache older than 90 days (--all: every one, probe baselines "
            + "too)",
        "       sindri context eval backtest [--arms a,b|all] [--since D] [--until D] [--limit N] [--detach] [--json]   (a job)",
        "       sindri context sources status [--json]   each context source's state and whether sessions may read context",
        "       sindri context map import <file>   check a map file, show its hash, and make it the current map",
        "       sindri context map export [<path>] [--json]   write the current map under $AW_SINDRI_HOME/context/exports/",
        "       sindri context map status [--anchor <key>] [--json]   the current map version and its counts, then how it was published or why it is held for "
            + "the code index (state: held, overdue, published, published-without-waiting, published-stale, published-by-hand; with --anchor, the lenses' "
            + "coverage of that node) (exit 1: no map yet, SND-CONTEXT-030)",
        "       sindri context map review [--list] [--limit N] [--json]   the draft's review queue; at a terminal, the loop (bulk accept, then accept / "
            + "reject / rename / move / skip each item); with --list, --limit or --json, the queue, read-only",
        "       sindri context map review accept|reject <node|edge:id> | rename <node> <name> | move <node> --under <node> | --undo <id>[,<id>…] | --drop "
            + "<id> | --repoint <id> --to <node> | --accept-deterministic   one reversible decision (terminal or app)",
        "       sindri context map review --history [--limit N] | --export [<path>] | --apply <file> | merge <node> --into <node> | add <node> <name> "
            + "[--under <node>] | delete <node>   each is sent at once, from a human or an agent session",
        "       sindri context map promote       make the latest draft current when nothing is left to decide (SND-CONTEXT-046); from a human or an agent "
            + "session, with no challenge",
        "       sindri context map propose <file> [--json]   a scoping run's surfaces (run, repo, surfaces) as proposals in the draft; map proposals --run "
            + "<id> reads where they stand",
        "       sindri context map build [--detach] [--json]   propose the map from the repo into a draft as a job and follow it (Ctrl-C cancels the job, a "
            + "second Ctrl-C leaves); --detach prints the job id and returns (exit 0 succeeded, 1 failed or cancelled, 2 refused; SND-CONTEXT-040: the "
            + "heavy-job lock stayed busy)",
        "       sindri repo add <path> [--name <name>] [--detach] [--json]   add a repo to the profile as a job and follow it (the app's Add repo calls the "
            + "same route; Ctrl-C cancels the job, a second Ctrl-C leaves); the path is a git checkout, its main checkout is added; the profile then waits "
            + "for your approval (exit 0 added, 1 failed or Sindri not running, 2 refused: SND-SETUP-001 not a repo folder, SND-SETUP-002 already added or "
            + "the name is taken)",
        "       sindri repo onboard [<path>] [--detach] [--json]   onboard a repo of the profile by hand (default: the working directory's) as a job and "
            + "follow it: its hook step and 'repo.onboarded'; the setup service does the same on its own when a repo is added; never edits the profile (exit "
            + "0 onboarded, 1 failed or Sindri not running, 2 refused: SND-SETUP-004 the profile does not name that repo)",
        "       sindri context map refresh [--detach] [--json]   build the map, let the cleanup agent settle its review queue and promote it, as a job, with "
            + "no human step (the context-map-refresh service does this when a mapped repo's checkout moves along its default branch); exit codes as build",
        "       sindri context pin set <name> [--id ID] [--summary T] [--alias W]... [--feature K]... [--clear-aliases] [--clear-features] [--if-hash H] "
            + "[--detach] [--no-start] [--json]   pin a concept in the profile's index.concepts as a job and follow it (the app's Pin this calls the same "
            + "route): an omitted flag keeps the stored value, --alias or --feature replaces the list, --clear-* empties it; it never approves, it prints the "
            + "hash to run 'profile approve' with; an agent session may run it (exit 0 written, 1 failed, Sindri not running or a session refused, 2 invalid "
            + "input; --if-hash: the profile moved, SND-PROFILE-003)",
        "       sindri context pin set --from-file <list.txt> [--if-hash H] [--detach] [--no-start] [--json]   pin a pasted list in one write: one concept "
            + "per line (Name: definition), or blocks with a blank line between, bullets dropped, a trailing (also: word, word) gives the words; the first "
            + "100 are taken; a line with no name writes nothing (SND-CONTEXT-177)",
        "       sindri context pin remove <id> [--with-folder-rules] [--if-hash H] [--detach] [--no-start] [--json]   unpin a concept; refused while it has "
            + "paths, dependsOn or owns unless --with-folder-rules (SND-CONTEXT-175); never approves",
        "       sindri context pin list [--json]   the profile's pins (id, name, words, features, where each is set) and the live profile hash to pass to "
            + "--if-hash; runs without the control plane",
        "       sindri context map whole [--detail auto|nodes|areas] [--area <key>] [--locate <key>]... [--map-version V | --draft] [--repo R] [--json]   the "
            + "whole map in one read: every node and edge when it fits 500 nodes, else one line per feature area with the edges between areas; --area opens "
            + "one area in full; --locate names the area of a key",
        "       sindri context lenses <anchor>... [--depth <0-4>] [--hops <state,flow,dependency,component>] [--draft | --map-version V] [--json]   the "
            + "intent, product and code lenses of one or more nodes, with conflicts and coverage",
        "       sindri context subgraph <key>... [--keys-from <file|->] [--depth <0-4>] [--map-version V] [--json]   the bands, edges, conflicts and coverage "
            + "of up to 1000 nodes and what they reach; unknown keys are listed as missing",
        "       sindri context page list [--suggested] [--concept C] [--repo R] [--json]   the pages a person named, each with its actions and the concepts "
            + "they express and whether code was found; --suggested lists the pages the map offers that nobody named (exit 1: not running, no map, unknown "
            + "concept or repo)",
        "       sindri context page set <name> [--id ID] [--repo R] [--surface KEY] [--action \"Name[=KEY][->c1,c2]\"]... [--if-hash H] [--dry-run] "
            + "[--detach] [--no-start] [--json]   name a page in the profile's index.pages as a job and follow it: it replaces the page with that id by what "
            + "the flags say (every action gets an id); --action takes the action's name, then =KEY for its map action, then -> and the concepts it expresses "
            + "(a pin's or a map concept's id, or an exact name); --surface and the action keys must be in the current map; --dry-run checks exactly as a "
            + "write does and prints the rows that would change; it never approves, it prints the hash to run 'profile approve' with; an agent session may "
            + "run it (exit 0 written, 1 an unknown concept or key, no map, Sindri not running or a session refused, 2 invalid input or a refused write)",
        "       sindri context page set --from-file <pages.yaml> [--if-hash H] [--dry-run] [--detach] [--no-start] [--json]   set every page of a file in one "
            + "write: the profile's own 'index: pages:' shape, or a bare 'pages:' list",
        "       sindri context page remove <id> [--if-hash H] [--detach] [--no-start] [--json]   remove the page with that id (SND-CONTEXT-257 when there is "
            + "none, with the nearest ids); never approves",
        "       sindri context search <words> [--limit N] [--area <key>] [--repo R] [--map-version V | --draft] [--json]   ranked full-text search over the "
            + "map: node labels, file paths, record titles, decision wording and quotes, best match first (default 50 hits, at most 200; the last word also "
            + "matches as a prefix)",
        "       sindri context history <anchor>... [--since T] [--before T] [--draft | --map-version V] [--json]   the stored records, decisions and landed "
            + "changes behind one or more nodes; --before cuts them to the world as of that time (T: RFC 3339 or YYYY-MM-DD)",
        "       sindri code-index status [--repo R] [--json]   each repo's code index: state, commit, layers and counts (exit 1 when a repo is not ok)",
        "       sindri code-index symbols <query> [--repo R] [--prefix] [--concept C] [--json]   symbols by name, path, path#name or ref (exact), or by name "
            + "prefix; --concept C only those of one concept pin",
        "       sindri code-index callers|callees <ref> [--depth 1..8] [--repo R] [--json]   the edges into or out of a symbol, each with its basis, "
            + "confidence and coverage (partial reads 'none found', never 'none')",
        "       sindri context code <anchor>... [--draft | --map-version V] [--json]   the files, tests, data things and schema files of one or more nodes, "
            + "with a lexical search of the repo at the map's commit",
        "       sindri context filemap --repo <repo> [--path <dir>] [--unmapped] [--draft] [--json]   a directory's children with their map status; filemap "
            + "accept|reject <link-id> decides a suggested file link",
        "       sindri context sources sync [<source>] [--detach] [--json]   sync the intent sources now as a job and follow it (Ctrl-C cancels the job, a "
            + "second Ctrl-C leaves); --detach prints the job id and returns; a second start while one runs is SND-JOB-409",
        "       sindri remote connect <ssh host> [--json] [--exit-on-stdin-close] [--no-pair]   keep a tunnel to the Sindri on another machine: Sindri starts "
            + "your own ssh (your config, agent and known_hosts; it never answers a host-key question), reads the host's RemotePort, pairs over that ssh "
            + "login with no typed code, and forwards a loopback port to it until Ctrl-C; a dropped tunnel is made again; one state line per change (--json: "
            + "one JSON object per line); --exit-on-stdin-close ends it when its stdin closes (the app's); a launched session is refused (SND-AUTH-002); "
            + "AW_SINDRI_SSH_CONFIG names another ssh config (exit 0 ended by you, 1 it needs you: host key, login, no Sindri there, remote access off, "
            + "revoked, 2 refused or invalid)",
        "       sindri remote list [--json]   the hosts this machine connects to with each tunnel's state and local port, then the ssh config aliases not "
            + "added yet; never prints a device token; starts nothing",
        "       sindri remote disconnect <ssh host> [--forget] [--json]   end that host's tunnel: the recorded 'remote connect' is asked to stop, by its "
            + "recorded pid and start time, and its ssh ends with it; the host's own Sindri keeps running; --forget also drops the host's entry and device "
            + "token, so the next connect pairs anew (exit 0 done, 2 no such host (SND-REMOTE-020), still held (SND-REMOTE-019) or refused)",
        "       sindri transcripts list [--since <YYYY-MM-DD|RFC 3339|7d>] [--provider claude-code|codex|cursor|antigravity|agy] [--repo PATH] [--subagents] "
            + "[--json]   the local Claude Code, Codex and Cursor sessions written since the time (default 7d), newest first: ref, provider, last written, "
            + "human turns, repo; --subagents lists spawned agents too; in process, never starts serve (exit 0 ok, 1 a read failed, 2 usage)",
        "       sindri transcripts show <ref> [--json]   one session's turns in order: role, time, an assistant turn's tool names, the scrubbed text (fenced "
            + "as untrusted unless a person runs it on a terminal); resume copies are left out (exit 0 ok, 1 unknown ref or unreadable file, 2 usage)",
        "       sindri wf validate <file> [--skills <dir>] [--json]   check a workflow graph in-process: findings naming node and field with the fix, or its "
            + "hash; --skills checks run_skill nodes against that skills folder (exit 0 pass, 1 findings, 2 error)",
        "       sindri wf blocks [--json]   the block types a workflow can use, grouped as the picker shows them, with config fields, outputs and branches "
            + "(exit 0 ok, 1 not running)",
        "       sindri wf docs [<question words>] [--page <slug>] [--json]   search the workflow docs, read one page (--page block-schedule) or list the "
            + "pages (exit 0 ok, 1 not running, 2 unknown page)",
        "       sindri wf run <slug> [--revision <n>] [--payload JSON] [--json]   start a run of the workflow's active revision by hand (--revision: that "
            + "saved revision once, the active one stays): started, queued or skipped by its concurrency (exit 0 ok, 1 not running, 2 refused)",
        "       sindri wf test <slug> [--revision <n>] [--payload JSON] [--with-model] [--with-agents] [--json]   test run of the workflow's newest saved "
            + "revision (--revision: that one) after it passes the activation checks, follow it until it ends: nothing real is sent or written, and the model "
            + "and agents stay off unless asked; a paused or never-activated workflow can be tested (exit 0 passed, 1 not running, 2 refused or invalid, 3 "
            + "ran and failed)",
        "       sindri wf list [--json]   the workflows that are not archived: slug, name, active revision, who saved the newest (exit 0 ok, 1 not running)",
        "       sindri wf show <slug> [--revision <n|latest>] [--json]   one workflow: the revision it runs (or the saved revision --revision names), who "
            + "saved its newest, its nodes and edges (--json adds the spec and node positions; exit 0 ok, 1 not running, 2 unknown)",
        "       sindri wf runs <slug> [--status S] [--since T] [--until T] [--before R] [--json]   a workflow's runs, newest first, 50 a page, with status "
            + "and trigger; --status running|ended|failed|cancelled (comma-separated), --since and --until ISO-8601 start times, --before <run> the older "
            + "page (exit 0 ok, 1 not running, 2 unknown or invalid)",
        "       sindri wf clear-notes [--json]   clear the workflow notes on Needs you; questions and failed runs stay (exit 0 ok, 1 not running, 2 refused)",
        "       sindri wf seen <run> [--json]   mark a run seen: a failed run leaves Home, a run's notes leave Needs you (exit 0 ok, 1 not running, 2 refused "
            + "or unknown)",
        "       sindri wf run-show <run> [--json]   one run with what each node did (exit 0 ok, 1 not running, 2 unknown)",
        "       sindri wf wait <run> [--timeout 5m] [--after <version>] [--json]   wait until the run asks something or ends; up to 10m, waits out a restart "
            + "once reached, --after skips the questions already seen (exit 0 answered, run it again included, 1 not running, 2 unknown or invalid)",
        "       sindri wf create <slug> (--template <name> | --file <spec.json>) [--json]   make a workflow, off, at revision 1, from a starter template or a "
            + "spec file (exit 0 ok, 1 not running, 2 refused)",
        "       sindri wf edit <slug> --base <revision> (--ops <json> | --ops-file <file> | --file <spec.json>) [--json]   edit by ops (all apply or none) or "
            + "replace the whole graph; a stale --base is refused with the current revision",
        "       sindri wf validate --slug <slug> [--revision <n>] [--json]   check a stored workflow as if it were being activated (the file form above runs "
            + "in process)",
        "       sindri wf activate <slug> [--revision <n>] [--json]   turn the workflow's triggers on at a revision (the newest by default) after the "
            + "activation checks",
        "       sindri wf pause <slug> [--json]   turn the workflow's triggers off; revisions stay and runs in flight keep going",
        "       sindri wf delete <slug> [--json]   delete a workflow that is off with no run going: it leaves the list for good, revisions and runs stay "
            + "readable, its resources are deleted",
        "       sindri wf cancel <run> [--json]   ask a run in flight to stop (exit 0 ok, 1 not running, 2 refused)",
        "       sindri wf rerun <run> --from <node> [--input <json>] [--continue] [--json]   start a new run of that run's revision: steps before <node> keep "
            + "their stored output, <node> and the steps after it run again; --continue finishes an interrupted, lost or idle <node> on its saved worktree "
            + "and branch (exit 0 ok, 1 not running, 2 refused)",
        "       sindri wf switch <run> <node> [--item <index>]   close the node's session and continue its work on another agent in the same worktree; a node "
            + "continues once (exit 0 asked, 2 refused)",
        "       sindri wf takeover <run> <node> [--item <index>] [--json]   take the run_agent node the run waits on over: its timeout pauses and only you "
            + "report it (exit 0 ok, 1 not running, 2 refused)",
        "       sindri wf handback <run> <node> [--item <index>] [--json]   hand a taken-over run_agent node back: its timeout resumes with what was left "
            + "(exit 0 ok, 1 not running, 2 refused)",
        "       sindri answer <run>/<node> (--text T | --choice C) [--note N] [--item N] [--json]   answer the question an ask_owner node waits on, as "
            + "yourself (the timeline shows your actor: human:<client>, session:launch:<launch id> or session:<client>); the node must be waiting and a "
            + "choice must be one it offers (exit 0 answered, 1 not running, 2 refused)",
        "       sindri takeover <run> <node> [--item <index>] [--json]   short form of 'wf takeover'",
        "       sindri handback <run> <node> [--item <index>] [--json]   short form of 'wf handback'",
        "       sindri workflow complete <run> --run <token> --outcome <o> [--output <fact>=<file>]... [--nonce <n>] [--json]   report an open run_agent node "
            + "(exit 0 applied, 1 not running, 2 invalid, refused or error)",
    ];

    internal static readonly string Text = string.Join('\n', [.. _verbs, "exit codes: 0 ok, 1 attention needed, 2 error"]);
}

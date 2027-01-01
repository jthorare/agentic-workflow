# Seams of the linux team

Version 10, 2026-12-25. Written against `main` at fef41f835f. `linux` owns this file. `work` and `mac` build on it.
**New in version 10, for work, mac and linux (issue 6774):** 1 - a text in the first message of an agent that starts is not taken back (`SND-WAKE-013`). 2 - a resume that is asked for reads `starting`. 3 - `repo` also wins over a repo that the card or its board names and that is not on this computer. 4 - the board read and the board's session list hold the agents that a card's own session links started. 5 - a card on the board read has `agentEnded`; left out means unknown, never that the agent runs.
**New in version 10, for work (a column's skill, issue 6782):** 1 - "The skill of a column": the in-process call, its two ports, the refusals `SND-WAKE-018` and `-019`, the outcome `cancelled`.
**New in version 9, for work, mac and linux (Start and Resume, issue 6774):** 1 - `repo`, an empty `text` for Start, the answer's `session`, the refusal `SND-WAKE-017`. 2 - `session`, and the routes of a card with no agent, an ended one and a run's question. 3 - the card's first agent is the card's Mate.
**New in version 8, for work and mac:** 1 - `POST /sindri/attachments` takes a file without a card too. Then it is for the home Mate, and only the Mate may read it. 2 - From L46 on `POST /sindri/boards/cards/{card}/reply` takes `attachments`, by the same rules as the wake call.
To change a seam: open an issue titled `[seam] <name>` with the label of the linux team. A seam changes only in this file, and only after the teams named in it have answered.
Words: a **seat** is the one place on a card where an agent may work. A **step agent** is the agent a workflow step started. A **card's Mate** is the agent that takes typing when no step agent runs. A **launch** is one started agent session, with an id `LCH-...`.
Everything here is an agent default unless it says "owner decision".

| # | Seam | Built by | Used by |
|---|---|---|---|
| 1 | Wake the agent of a card | linux L4 | work (card panel, card's Mate, event workflows), mac (phone card page) |
| 2 | Read the seat of a card | linux L4 | work, mac |
| 3 | The card's Mate: who fills in what | linux gives the seat, work gives the Mate | work |
| 4 | What a step shows after a restart | linux L2 | work (card), mac (phone), linux (run page) |
| 5 | A step that must not run twice | linux L3 | work (blocks in templates) |
| 6 | A good version of main | linux L6 | linux (automatic updates), work (the "Shipped" setting of a board) |
| 7 | The Mate drawer's server routes, and who started a terminal's session | linux L5, L16 | mac |
| 8 | Shared files | rule table | all |
| 9 | The five numbers of each week | work gives the command, linux an event | all |
| 10 | Run a workflow as a tool | linux F5 | work (checks, the board's list of workflows its agents used) |

## 1. Wake the agent of a card

`POST /sindri/agents/wake` (`WakeCardAgent`, class `desk`). CLI `sindri board card wake <card> | --pr <owner/name#N> [--text T | --stdin] [--request-id UUID] [--json]`. MCP `card_agent_wake`. Workflow block: `board_card_wake`, see "The block" below.

Request:

| Field | Type | Rule |
|---|---|---|
| `requestId` | lower-case UUID | Required. The same request again gives the first answer again and sends nothing. "The same" means the same `text`, `provider`, `model`, `effort`, `expectSeat`, `when` and `attachments`. This is looked at before `expectSeat`. A field that is left out and a field that is null count as the same value. |
| `card` | card id | Exactly one of `card` and `pull` |
| `pull` | `owner/name#N` | The server finds the card. No card, or more than one, is a refusal, never a guess. |
| `text` | up to 4,000 characters | May be empty or left out for Start and Resume (the owner, the paired phone or an agent session): an agent that is missing starts or resumes, and nothing is typed. A live agent is only named. No terminal window opens for an agent that a wake starts or resumes in tmux: the card shows the terminal. With `host` `none` in launcher.json the viewer still opens, because there it starts the agent. With `host` `t3` the T3 app opens, because the card cannot show that session. Else 1 to 4,000 characters; may be empty when `provider`, `model` or `effort` is sent (L24), or when there are `attachments` (L46). What the agent is told. Stored redacted. Text from a PR or an issue is fenced as untrusted by the server. |
| `source` | `owner`, `phone`, `pr-event`, `mate`, `workflow` | Required. Decides the fence and the wording. It grants nothing: rights come from the caller. An agent session that writes `owner` or `phone` gets `SND-WAKE-012`. So does the home Mate: it arrives as `human:mate`, so the server also looks at `IsMate`. The home Mate can still write to a card's agent: with `source: mate` and `when` as `turnEnd`, its text goes in at the end of the turn or waits in the queue. |
| `eventKey` | text, 200 characters at most | Required for `pr-event`: for example `checks:<head sha>` or `conflict:<head sha>:<base sha>`. One wake per card and key, whoever asks. |
| `expectSeat` | integer | Optional. The `generation` the caller saw. If it differs, nothing is sent. Required with `provider`, `model` or `effort`, and with `when: now` or `interrupt`. Built so far: alone on a plain message, and with `provider`, `model` or `effort`; `when: now` and `interrupt` are `SND-WAKE-099`. |
| `provider`, `model`, `effort` | as in seam 2 | Optional, from L24 on. Left out, everything stays as it is. Built before L24: `provider` chooses the agent of a card that has no conversation, or whose conversation cannot be resumed (issue 6916). Another `provider` switches the card's own agent (issue 5696); the same one is a normal wake. Only the owner and the paired phone may send them; the server looks at the caller, not at `source`. |
| `when` | `turnEnd`, `now`, `interrupt` | Optional; `turnEnd` when left out. `now` types into the running turn. `interrupt` stops the turn, waits for the proof that it ended, then sends. The step stays the same running step: the stopped turn is not its end and not its failure. Only the owner and the paired phone may send the last two; the server looks at the caller, not at `source`. |
| `repo` | a repo's name or `owner/name` | Optional. Used when neither the card (pull request, issue, branch) nor its board nor its work item names a repo, or when the one named there is not a repo added to Sindri. It must be a repo added to Sindri, else `SND-WAKE-017`. |
| `attachments` | list of ids | Optional, from L46. Files kept with `POST /sindri/attachments`, which takes the card. Without a card the file is for the home Mate. The agent gets their paths. An unknown id, or one of another card, is refused and nothing is sent. |

Answer `200`, for repeated requests and while the agent starts too:

| Field | Values |
|---|---|
| `requestId`, `card` | as sent or found |
| `outcome` | `delivered` (typed into the live agent), `queued` (kept in order; goes in at the end of the turn, or when the agent is back), `resumed` (Sindri has asked for the start of a new session that goes on with the old conversation), `started` (a new agent began), `answered` (the text answered the question the agent waits on), `uncertain` (sent, arrival not proven; nothing else is sent until the agent's conversation settles it or someone looks), `cancelled` (taken back before it was sent) |
| `text` | only with `resumed` and `started`, which speak of the agent alone: what became of the text, as `queued`, `delivered`, `uncertain` or `cancelled` (issue 7124). Left out for a wake without text |
| `occupant` | `step` or `mate` |
| `launch`, `run`, `node` | the launch; run and node only for a step |
| `session` | the launch's terminal session, `claude-code/snd-<launch>`, for `GET /sindri/agents/claude-code/snd-<launch>/terminal`; null without a launch. Attach to it at once: it can take some seconds until the session is there |
| `conversation` | `same` or `new` |
| `note` | why the conversation is new, else null |
| `warning` | text or null, from L31 on: a start by the owner or the phone goes on with low memory or a nearly full disk and says so here |
| `generation` | the seat's number right after this call. It grows when the new session has started, so `started` and `resumed` can still hold the old number: read the seat again before the next `expectSeat` |

**A lost agent, and an uncertain message (#6386).** An agent that Sindri lost and whose session is still there keeps the seat: a wake answers `SND-WAKE-001` with the launch, says what the person can do, and keeps the message in the queue. The seat is free when a finished scan no longer has the session; no scan, a failed scan or a timeout means "can't tell". `POST /sindri/boards/cards/{card}/reply/release` also takes the `requestId` of an uncertain wake, from the owner or the paired phone only; that message is never sent again.

**A reply that waits (POST .../reply and GET /sindri/board-cards/{card}).** `reply.waiting` lists the waiting replies in their order: `{replyId, note, text, from, givenUp}`, with `text` the first 80 characters (fenced for an agent session) and `from` `owner`, `phone` or the caller's id. A person's waiting reply goes only to the agent that person saw, or to a launch that continues its conversation; while another agent has the card it keeps waiting, says so in `note`, and holds nothing back. When no agent runs and something keeps it from coming back, such as a missing repo folder, `note` is the sentence of `agent.waiting[].note`. While `reply.pendingReplyId` or `agent.refusal` has a value, `note` stays the general sentence, because the card then says what to do first. `reply.canWait` is there when no agent runs and a Claude Code session of the card can be resumed; a reply then takes `reply.target` and `accepts:["queued"]`. The first version queues only for agents that report the end of their turn (Claude Code). A message taken back answers `cancelled`; Sindri refuses a repeat of a released one with `SND-BOARD-013`: send it again with a new id.

**Take a message back.** `POST /sindri/agents/wake/cancel` with `{requestId}`. Only the owner and the paired phone may call it. It works while the message waits, and answers `200` with `requestId`, `card` and the outcome `cancelled`. The answer also has `text`, the whole message as stored (redacted), so the box can show it again; it is there only with `cancelled`, also on a repeated call.

- It takes the same card lock as the delivery. So a message is delivered or taken back, never both.
- The same call again gives the first answer again.
- A text in the first message of an agent that starts is sent: the call answers `SND-WAKE-013`. After a failed start it can be taken back.
- A wake that comes again with the `requestId` of a message taken back sends nothing. It answers `cancelled`.
- "Send now" on a waiting message is this call, then a wake with `when: now`, `expectSeat` and a new id. The app keeps the text until the second call has answered.

The phone may make these calls. It can take back a waiting message of the owner or the phone. If the phone holds the text, that comes back. Otherwise it shows `text` from the `cancelled` answer, which is the whole message as stored (redacted). It has no button for `now`, `interrupt` or `effort` today. Who adds one posts its picture first.

What the server does, in this order, under the card's lock (`CardAutomationGate`):

1. The request id is known: answer where its message stands now, or `cancelled` when the message was taken back. This comes before the card's state, so a request that comes again gets its answer when the card is hands-off or off its board. The caller's right is checked first, against the card that holds the message.
2. The card is hands-off or removed: refuse. An event key that the card already has gives its first message's answer.
3. The step agent lives and waits on a question, and `source` is `owner` or `phone`: the text answers it (`answered`), whatever `when` says. With `now` or `interrupt`, `note` says so. Any other source: `queued`.
4. The step agent lives: type the text at the end of its turn (`delivered` or `queued`), or at once with `when`. If `now` or `interrupt` can't be done, the outcome is `queued` and `note` says why. The same holds for a live card's Mate.
5. The step is being continued after a restart: `queued`. The text goes in with the continuation.
6. The run waits with no agent (an `ask_owner` question, a PR wait): the card's Mate gets it. The question stays open. For `pr-event`, a PR wait that waits on this same event keeps it, and the answer is `queued` with the run's id.
7. Nothing runs: the card's Mate takes it. It resumes the Mate's own conversation (`resumed`); without one, the last step agent's conversation on the card's saved branch (`resumed`); without that, it starts new with the branch, the PR and the last step's end (`started`).

**A switch of the agent (L24).** When a step holds the seat, its own switch (L21) does it and the text waits for it. An open question stays open. The switch at a limit happens inside Sindri and does not use this call. L24 adds three refusals, `SND-WAKE-009`, `SND-WAKE-010` and `SND-WAKE-015`. Nothing is closed then. An agent whose usage Sindri cannot read is not refused. Built so far: `provider` for the card's own agent, alive or ended (issue 5696). Sindri checks everything first, then stops the old agent, then starts the new one in the same worktree and branch, and cleans nothing. A stop that is not confirmed starts nothing. A working agent, one that asks, one with unsent text or a waiting message refuses with `SND-WAKE-020`. A background command refuses once: the same switch with a new `requestId` ends it. The new agent gets the card's brief with the cause `switched`, then the handoff and the old agent's last message as data. While it starts, the seat reads `starting` and each other message waits for it. When it doesn't start, the next wake resumes the old conversation. linux, work and mac agreed on 23 December.

Refusals. Each is a problem body with `code`, `detail` and a `fix` line: A refusal that comes after the lookup of the request id also has `kept`: `true` when the card's queue holds a message with this id, `false` when none was taken. `SND-WAKE-001` always says `true`: the message is kept and goes in when the agent takes a line again. A refusal from before the lookup (a bad request, `SND-WAKE-007`, `SND-WAKE-012`, a 503) has no `kept`.

| Code | HTTP | When |
|---|---|---|
| `SND-WAKE-001` | 409 | The card already has an agent that Sindri can't type into (scroll mode, or its state is unknown). Nothing starts beside it. Holds `launch`. |
| `SND-WAKE-002` | 404 | No card holds that pull request. |
| `SND-WAKE-003` | 409 | More than one card holds it. Holds `cards`. |
| `SND-WAKE-004` | 409 | `expectSeat` is old. Holds the new `generation`. |
| `SND-WAKE-005` | 409 | The request id was used for another request. |
| `SND-WAKE-006` | 409 | The queue of the card is full: 32 messages or 1 MiB (the limits of `card_stage_turn`). |
| `SND-WAKE-007` | 403 | An agent session asks for a card that is not its own. |
| `SND-WAKE-008` | 409 | An earlier message to this card is `uncertain`. Look at the terminal, then release it. |
| `SND-WAKE-009` | 409 | From L24 on: the agent is not installed or not signed in. |
| `SND-WAKE-010` | 409 | From L24 on: the agent is out of usage. Holds the reset time when Sindri knows it. |
| `SND-WAKE-011` | 409 | Three different failed tries on this card (L44). For `pr-event` only failed checks (`checks:`) are refused; a comment or a conflict still reaches the agent. `mate` and `workflow` are refused. A message of the owner starts the count again. |
| `SND-WAKE-012` | 403 | The caller is not the owner or the paired phone, and wants one of these: `when` as `now` or `interrupt`, another `provider`, `model` or `effort`, a message taken back, an uncertain message released, or `source` as `owner` or `phone`. |
| `SND-WAKE-013` | 409 | The message to take back is being sent, delivered already, or `uncertain`. |
| `SND-WAKE-014` | 404 | No message with this `requestId` to take back. |
| `SND-WAKE-015` | 409 | From L24 on: the model doesn't offer this `effort`. Holds the values it offers. |
| `SND-WAKE-016` | 404 | From L46 on: an attachment is unknown or belongs to another card. |
| `SND-WAKE-017` | 409 | No first agent can start: neither the card, its board, its work item nor the request names a repo of this computer. `kept` is `false`. Send the call again with `repo`. |
| `SND-WAKE-020` | 409 | The card's agent can't be switched now: a turn runs, it asks, text is unsent, a message waits, a person took over, or it did not stop. Also once while a command of it runs in the background. `kept` is `false`. |
| `SND-BOARD-003` | 403 | Hands-off or removed (exists today). |
| `SND-LAUNCH-020` | 503 | Not enough memory, or the disk is nearly full (L31). The message is kept and the agent starts by itself when there is enough again. The answer has `Retry-After`. |
| `SND-API-010`, `SND-API-011` | 503 | The views rebuild or lag (exist today). Try again. |

### The skill of a column

`IColumnSkills.Send(ColumnSkill)` in `Core/Boards` (issue 6782, F4). Only Sindri's own code calls it. There is no HTTP, MCP or command line form, and a request from outside with `source: column` gets `SND-WAKE-012`.

| Field | Rule |
|---|---|
| `Card` | the card that entered the column |
| `Skill` | `name` or `plugin:name`, exact case |
| `Input` | `None`, `Pull` (the number of the primary pull request), `Ticket` (the card's issue key, as stored), `Branch` (the card's branch link) or `Path` |
| `Output` | with `Path` only: the name of an output that an earlier skill reported. Sindri reads the value through `ICardSkillOutputs`. None, or `spec`: the card's spec, which is that output, else the newest evidence link that is a relative `.md` path in the repo (no `..`, leading `/` or space). A path with `spec` in it goes before a newer one without |
| `Args` | optional, from the column's rule and never from the card: fixed arguments such as `--no-champion`, at most 200 characters of letters, digits and `. _ : / = , + -`, one space between two |
| `EventKey` | `column:<column id>:<entry>:<try>:<position>`. One key sends once, across repeats and a restart. The try is 1. The position is the place of the skill in the column's list, from 1 |
| `Outcomes` | the words the agent may end the skill with, from the rule's `outcomeRoutes` and `outcomeDestination` (plus `blocked` and `needs-answer`); when null or empty, defaults to `done`, `blocked` and `needs-answer` |

It types `/skill value args` (Claude Code, Antigravity) or `$skill value args` (Codex) and the sentence that asks for `board_card_finish`, at the end of the agent's turn. It is no prompt of the owner: the prompt hook writes no `.owner-prompted` for it. It answers no open question, so the line waits. A card with no agent gets one whose first message starts with the line; the title and notes are in the file `.sindri-card.md` of its worktree, marked as data, and Claude Code's system prompt (or, for Codex and Antigravity, the rest of the first message after the line) names it. An ended agent is resumed first. A Codex or Antigravity agent of a card reports no turn end, so Sindri types nothing into it: the line starts the card's first agent, and `SND-WAKE-018` refuses it for one that runs, starts or can be resumed. A waiting line whose card gets an agent that can't take it (another form, an unsupported agent, or one that gets messages only in its terminal) is dropped, `cancelled`. The line goes to the card's own agent only: while a run of the card is open it stays `queued`, and goes in after the run is over. An owner's message that an earlier start left behind goes first; the line follows at the end of that turn. A start that fails keeps the line waiting, and the column does not try again by itself. The card says why the start failed. Start, or a move out of the column and back, sends the line. A later agent of the card gets it typed, never inside its first message.

The answer is `delivered`, `queued`, `resumed`, `started`, `uncertain` or `cancelled`. Before Sindri types a waiting line it looks at the card again under the card's lock. The card left the column, entered it again, or is hands-off: the line is dropped, `cancelled`, its key stays used, and the card's history says "Not sent" with the line.

| Code | When |
|---|---|
| `SND-WAKE-018` | the skill isn't installed for the card's agent, or that agent isn't Claude Code, Codex or Antigravity, or it gets messages only in its terminal |
| `SND-WAKE-019` | the card has no such value, or the value has a space, line break, control character, quote, backslash or leading dash, or the redaction would change it; also when the rule's `Args` can't be typed |

A refusal (also `SND-WAKE-006`) sends nothing and uses up no key. `SND-WAKE-011` doesn't count here.

**Which moves send (F9, the column rule).** A move by a person, an agent or a run sends it, and so does a pull request that moves the card to In Review. Linear sync, a pasted issue, adding a card and accepting from triage don't. Neither does a merge that moves the card to Done, the settle step for a merged card, or a draft pull request that moves the card to Drafts. A circle stops: a move by an agent, a run or a pull request into a column that such a move already brought the card into, with no move by a person in between, sends nothing, and the card says why.

**What F9 must do.** Nothing else shows a refusal or a failed start. F9 shows `SND-WAKE-018`, `-019` and a `cancelled` answer on the card. After a start that failed, F9 sends nothing by itself; the card says what to do.

**What work supplies.** `ICardColumnEntry.Current(card)` answers the column and a number that differs for every entry. F9 counts entries and registers its own. Until then the number is the ledger sequence of the card's last "added", "moved", "reopened" or "restored" line. `ICardSkillOutputs.Find(card, name)` answers a reported output; until F10 it answers nothing.

**When a skill is installed.** The agent that gets the line must have it. A save asks only that one of the three agents has it, because a column holds cards of every agent.

For Claude Code, by exact name, a folder `skills/<name>/SKILL.md` (the folder's name, or `name` in its front matter) or a file `commands/<name>.md`, in one of these places:

1. Claude Code's config folder (`CLAUDE_CONFIG_DIR`, else `~/.claude`; a sandboxed agent: Sindri's agent home).
2. `.claude` of the agent's worktree, or of the repo's checkout for a card with no agent.
3. A plugin that `plugins/installed_plugins.json` lists and `enabledPlugins` of the settings turns on. Its skill runs as `plugin:name` and as `name`.

A skill that says `user-invocable: false` does not count. Claude Code's own bundled skills and an organisation's skills do not count.

Codex and Antigravity know a skill `skills/<folder>/SKILL.md` by the `name` in its front matter, else by its folder. A file with no front matter does not count, and neither does a plugin's skill. They look in these places:

| Agent | Folders that hold `skills/` |
|---|---|
| Codex | `CODEX_HOME` (else `~/.codex`), `~/.agents`, and `.agents` and `.codex` of the worktree or checkout. A sandboxed agent: Sindri's agent home instead of the first two |
| Antigravity | `~/.gemini/config`, `~/.gemini`, `~/.agents`, and `.agents` of the worktree or checkout. A sandboxed agent: only the last |

### The brief of a column

F25 of #6774, agreed in [#6858](https://github.com/jthorare/agentic-workflow/issues/6858). A column has a list of workflows and guidance in plain words. The card's agent gets both with a text that Sindri sends it. `work` built it.

**What work supplies.** `ICardColumnBrief.Current(card)` in `Core/Boards`. It answers nothing when the card's column has no rule. Else it answers the column, `entry`, the guidance, and each workflow's `slug`, `purpose` and input names with `required`. `board_card_get` answers the same as `guidance` and `workflows`. A workflow that is not active is left out. Guidance has at most 2,000 characters, and a column has at most 20 workflows.

Only a person writes or changes guidance. Sindri refuses a write from an agent session. `POST /sindri/boards/{board}/bindings` takes `guidance` and `workflows` for a column's own rule. `board_binding_save` takes `workflows` only. A save keeps each part that it leaves out, and an empty value clears it. Guidance also outlives a rule that is removed and made again, so an agent can't clear it that way. The app has no field for either yet (F11).

**Which text brings it.**

| The column | Text that brings the brief |
|---|---|
| has a skill | each of its skill lines |
| has workflows or guidance, but no skill | the next text that Sindri sends the card's agent in that entry, once |

The brief never starts an agent, and Sindri never types a line only for it. For a column with no skill, Sindri records per card and entry that the brief went (`board.column.brief.sent`), so a restart brings it no second time. When the hook has not taken the file by the next text, that text brings the brief again. A new agent has seen no brief, so its first message always brings the current one.

**The file.** `$AW_SINDRI_HOME/launches/<launch>.brief`, one for each launch, readable by its owner only.

It is one JSON object with two fields. `prompt` is the text that Sindri types, exactly. `context` is the text that the hook prints. Sindri writes a temporary file and renames it, so the hook never reads a half file. The launch's cleanup removes it.

**When Sindri writes it.**

| The agent | Sindri writes the file |
|---|---|
| runs, also after a resume | when it types the text: after the last look at the card, under the card's lock, before the text goes to the terminal |
| is new | before the process starts, with its first message as `prompt` |

Sindri first removes the launch's old file, each time it types or starts with a text. An ordinary text, such as an owner's message, is typed without the card's lock. For that one Sindri reads the card again right before it writes the file.

A dropped line gets no file. A step's agent and a hands-off card get none. In a column with a skill, an owner's message gets none, also when it goes in before a waiting line.

A brief that Sindri can't read or write never holds the text back. The text goes in, and `board_card_get` still answers.

**`entry`.** The brief's column and `entry` come from main's `ICardColumnEntry`, the same one as the line's. When one of them differs from the line's, Sindri writes no file. For a column with no skill, they have to be the card's current ones.

**What the hook prints.** The prompt hook of the card's own agent reads its own launch's file. It reads both JSON texts with `jq` and compares the two `prompt` values. The whole values have to be equal. Then it prints `context` and removes the file.

It prints nothing in these cases, and it ends with exit code 0:

1. There is no file, or the hook can't read it.
2. The two `prompt` values differ, so the file stays.
3. The agent isn't Claude Code.

The hook calls nothing, so Sindri can be down or restarting.

**The text.** It has at most 4,000 characters. It starts with these two sentences:

```
This brief replaces earlier column briefs.
It is not the owner's answer to a question and not the owner's yes.
```

The guidance comes next, whole, as an instruction. Then comes the list, one line for each workflow: `slug`, `purpose` and the input names. The list is data, inside the mark of `UntrustedFence.Wrap("workflows", null, …)`. Each value stays on one line, and no value can end the mark.

A long brief loses whole workflows from the end of the list. Its last line then says to ask `board_card_get` for the rest. The guidance has its own limit where a person writes it, so Sindri never cuts it (F11, `work`).

**Tried in a real window (Claude Code 2.1.358).** The hook's output reached the model with a `/skill value` line, typed and as the first message. A pasted text of three lines, with quotes and a backslash, arrived unchanged and brought its brief too. Claude Code trims a typed text, so Sindri writes `prompt` trimmed. It wraps a long typed line in a `pasted_content` mark (300 characters arrived bare, 1,000 did not). Such a text brings no brief, and the next one does. A skill line is far shorter.

**The tests.**

1. A prompt equal to the file's `prompt` prints `context` and removes the file, also with quotes and line breaks.
2. A longer prompt, a shorter one, and one that quotes it print nothing and keep the file.
3. With no file, or one it can't read, the hook prints nothing and marks the turn as before.
4. The file exists before the line reaches the terminal.
5. A new agent's file exists before its process starts.
6. A dropped line leaves no file.
7. Another `entry` leaves no file, and the line goes in.
8. A brief that fails to read or write leaves the line going in.
9. In a column with a skill, an owner's message gets no file. A step's agent never gets one.
10. A long brief keeps the guidance, keeps whole workflows and names `board_card_get`.
11. A `purpose` with a line break or the mark's end stays one line inside the mark.
12. A sandboxed agent's hook reads its file.
13. In a column with no skill, the next text brings the brief once, also across a restart.
14. In a column with no skill, a card's entry starts no agent and types nothing.

### The block `board_card_wake`

It is on main (#6037). It takes `pr` and `headSha`, and leaves by `told`, `start` or `skip`. There is no second block: this is the only name. `wake_card_agent` of the first version of this file is dropped. If another branch brings a block for the same job, it is not merged; what it does better goes into this one. `event-pr-conflict` and `event-pr-review-comment` (#6003) use this block too and start no agent of their own.

L4 then adds to it. A graph written for the first form keeps its meaning:

| Addition | Meaning |
|---|---|
| config `event` | `checks` (default), `conflict` or `comment`. It picks the sentence the agent reads (#6003). |
| config `eventKey` | For a comment only: `comment:<delivery id>`, so that two comments on one commit are two events (#6003). The other keys are made by the block. |
| config `agentReply` | For a comment only, and then required: `true` when the last unquoted line of the whole comment ends with `<!-- sindri-agent -->`, as the poll says. `true` wakes nobody (#6003). |
| config `commenter` | For a comment only, and then required: the writer's login. The line tells the agent to act on that login's comments only (#6003). |
| a comment | It never leaves by `start`: with no card or no agent to go on with, the block leaves by `skip` with the reason. Hands-off and the last column hold for comments too (#6003). |
| config `whenNone` | `leave` (default): leave by `start`, and the workflow starts the agent, as today. `wake`: the server resumes or starts the card's Mate itself and the block leaves by `told`. |
| output `launch`, `conversation` | as in the answer above |

The block turns four refusals into the branch `skip` with a reason: no card, more than one card, hands-off, and three failed tries (`SND-WAKE-011`, from L44 on). The HTTP route refuses instead, because a person asked. While a step is being continued (seam 4), the block leaves by `told`, because the text is queued. The same holds for `SND-LAUNCH-020`: the workflow neither fails nor asks again, and one event key still means one wake.
`linux` changes the block, `work` changes the workflows that use it.

Promises:

- At most one agent per card is starting, live or stopping. A database constraint holds this, not only the lock: a partial unique index on `card_stage_session(card_id)` for the states `starting`, `live` and `stopping`. A card's Mate uses the reserved stage `@mate` in the same table. No new table.
- The parts of a run that work on one card at the same time (a `for_each` body, a reviewer beside a builder) belong to the run, not to the seat. Only the run's newest writing step holds the seat. Reviewers are never woken.
- One event key wakes at most one agent, also when two workflows see the same event and across a restart.
- `POST /sindri/boards/cards/{card}/reply` stays as it is for a question and a live terminal. It never starts an agent. The card panel uses `reply` while `GET .../agent` says `route: reply`, and `wake` when it says `route: wake`. From L46 on `reply` takes `attachments` too, by the same rules.

## 2. Read the seat of a card

`GET /sindri/boards/cards/{card}/agent` (MCP `card_agent_get`, `sindri board card agent <card> --json`). A read: it starts nothing. The same object is the field `agent` of `GET /sindri/board-cards/{card}`, so the panel needs no second call. `agent` is left out when the seat could not be read: a missing `agent` means "unknown", never "no agent", and a client shows it as unknown.

| Field | Values |
|---|---|
| `generation` | integer, 0 when the card never had an agent. It counts the agents that Sindri started for the card, a resumed one too. A start that failed does not count, nor does a linked session that Sindri did not start (issue 5696) |
| `occupant` | `step`, `mate` or `none` |
| `state` | `none`, `starting`, `working`, `asking`, `idle`, `reconnecting`, `continuing`, `paused` (needs a person), `ended`. During a switch: `starting` |
| `backgroundSince` | since when an `idle` agent's own background work runs (a build, a subagent), or null. The agent goes on by itself when that work ends, so the card is not free; `route` stays `wake`. Only an agent with Sindri's Stop hook has it |
| `route` | `reply`, `wake` or `none`: where typed text goes now |
| `refusal` | `{code, detail, fix}` when `route` is `none` |
| `lastFailure` | `{code, detail, fix, session}` or null; `session` (optional) is the failed launch's: an app ties the failure to the start it waits for by it, and without it (an older server) waits for a later seat read. Why the card's last start or resume failed, while nothing runs and `route` is `wake`. A press is not refused. It goes with the next start that works |
| `provider` | `claude-code`, `codex`, `cursor`, `antigravity` or null |
| `model` | the model, from L24 on; null when nobody sits there or Sindri does not know |
| `effort` | how hard the model thinks, from L24 on; null when nobody sits there or the model has no such choice |
| `launch`, `run`, `node` | as in seam 1 |
| `session` | as in seam 1: the session of `launch`, also of an ended one; null without a launch |
| `terminal` | the path of the live terminal route, or null |
| `lastTerminal` | the last output of an ended session, or null |
| `resumable` | true when the old conversation can go on |
| `question` | `{id, choices}` while a question is open, else null |
| `ownerPrompt` | `{id, at}` of the owner's last own prompt in this session, or null |
| `recovery` | the object of seam 4, or null |
| `queued` | how many messages wait |
| `waiting` | the messages that wait, oldest first: a list of `{requestId, text, source, at, givenUp}`. The text is redacted, as stored. `givenUp` is `true` when Sindri has stopped trying to send the message; a row without the field means `false`. "Take back" shows on rows whose `source` is `owner` or `phone`, and on a given-up row, whoever sent it |

**No `wake` route before it works.** A Sindri serves `route: "wake"` only for a case in which the wake call reaches an agent. What a card reads:

| The card | `state` | `route` | `occupant` | `resumable` | `launch`, `session` |
|---|---|---|---|---|---|
| never had an agent | `none` | `wake` | `none` | false | null |
| its first agent starts | `starting` | `wake` | `mate` | false | set |
| its ended agent is being resumed | `starting` | `wake` | `mate` | false | set: the new one |
| its agent runs | `working` or `idle` | `wake` | `mate`, or `step` | - | set |
| its agent ended (exit, ended by a person, limit) and can go on | `ended` | `wake` | `none` | true | set: the ended one |
| its own agent ended and its conversation is lost | `ended` | `wake` | `none` | false | set: the ended one. A wake starts a new agent |
| its agent is not proven gone (lost, or ended as idle until issue 6752) | `paused` | `none`, `SND-WAKE-001` | `none` | false | set |
| its run asks a question | `asking` | `reply` | `step` or `none` | false | null |
| anything else that is not built | `ended` or `none` | `none`, `SND-WAKE-099` | `none` | | |

A conversation is lost when its folder is gone, or when Claude Code holds no transcript of it and no turn of it ever ended. An agent closed before its first turn wrote none, for example at the trust question. Sindri does not look for the transcript of a sandboxed launch or of one the T3 host ran, so it resumes that one.

The board read's card has `agentEnded: true` when the board finds that the card's agent ended and can be resumed, so a column says Ended and offers Resume before the card is opened. It uses most of this read's checks and can differ from it; the card's own read is the stronger one. Left out means unknown, never that the agent runs or that it ended; an older server never sends it. It is also left out while the card has an open run or a resume that was just asked for, and for a lost conversation.

A wake of a card with no repo answers `SND-WAKE-017`, whatever the seat reads. `lastTerminal` is null for now: a screen keeps the last picture it drew itself.

While a question is open and no agent runs (an `ask_owner` step), typed text for the card's Mate is not built: the buttons call `reply` with the question's id.

`ownerPrompt` comes from the prompt hook of #5998, which writes `.owner-prompted` only for the owner's own prompt. L4 writes it for a Mate's launch too, with an id and a time. The card's Mate may pass on an answer only when `ownerPrompt.at` is later than the question. The file stops honest mistakes. It is no proof against an agent that wants to cheat, so it never allows a merge or spend by itself.

Event: `card.agent.changed` (public: `card`, `generation`, `occupant`, `state`). It invalidates the `card` view. Text is never in it.

The paired phone may call three routes: wake, take back and this read. `linux` adds them to `RemoteScope` and to the golden file `allowed-routes.txt` in the same PR (L4). `POST /sindri/attachments` stays closed to the phone.

## 3. The card's Mate

The card's first agent (issue 6086) is the card's Mate of this file: one agent for each card, by a launch id made from the card. Nobody builds a second one. It is not the Mate you talk to (`snd-mate`). Today it is Claude Code only, whatever the repo's default agent is. It works in a worktree of its own, gets `ICardMateBrief`'s text as launch instructions, and may edit, commit, push and open a pull request there. The one-agent promise holds by the launch id and the card's lock; no `card_stage_session` row is written.

- The first message holds the card and the caller's text. It stays `waiting` until the launch has started, then it is `delivered` and never typed. After a failed or lost start, the next start puts it into its own first message, and a repeat of the same id starts that next launch.
- A card with a pull request or a branch link: the first message tells the agent to check it out before anything else. It never takes a branch away from another worktree.
- An agent that ended by exit, its limit or a stop by Sindri (`interrupted`) goes on. A `lost` one goes on once a later finished scan no longer has its session, and reads `paused` until then. An `idle` one stays `paused`.
- The public form of `item.open-requested` leaves out what the new session is told.

Owner decisions: the panel shows the step agent's terminal while it runs; otherwise the same place takes typing and goes to the card's own Mate. It merges alone only where the owner allowed it for that board or card. It asks before deploying, deleting, extra spend or writing to people outside.

| Part | Who | Where |
|---|---|---|
| Seat, start, resume, stop, message queue, restart | linux | `Infrastructure/Launch/CardStageLaunches.cs`, `Features/WakeCardAgent/` |
| What the Mate is told, its tools, which repo folder it gets | work | port `ICardMateBrief` in `Core/Boards`, implementation in `Features/Boards` |
| The setting "may merge", per board and card, and its check | work | board settings; read at each merge, never cached in a prompt |
| Panel, words, pictures | work (desktop), mac (phone) | - |

`ICardMateBrief.For(card, cause)` returns `{ Instructions, FirstLine, Tools, Worktree, AllowPush, Provider, Model }` or a refusal. `linux` ships a plain default (reads the card and its PR, writes nothing), so L4 works before the work team's PR. The card's Mate runs in the same sandbox as a step on the card's saved branch. It is not the home's Mate (`snd-mate`) and shares no conversation with it.

A card has one agent: its own, which this page calls the Mate, or the agent of one workflow step.

**A step never stops an agent that works.** A workflow step that starts on the card waits, with no time limit, while the card's own agent:

1. is starting;
2. is in a turn, or nothing says that the turn ended;
3. has a text typed to it whose turn has not begun, or text typed in Sindri's own terminal that is not submitted (10 minutes after the last key in both cases);
4. asks the owner something, or has background work;
5. is live and has a message to take (a column's skill line that still waits does not count, because it is typed only when no run of the card is open);
6. has a terminal open on it (until 30 minutes with no key), or the owner typed in its terminal in the last 5 minutes.

An agent that was started or resumed with no words ends no turn. Ten minutes after its start it counts as at rest.

When none of this can be told, the step waits too, and says that Sindri can't tell yet whether the agent works. Text typed into a terminal window outside
Sindri, and not submitted, can't be seen. Sindri stops only an agent that is at rest, keeps its conversation and writes `board.card.agent.stopped`.
The step's node says what it waits for. A person ends the wait: finish or stop the agent, or cancel the run. Hands-off cancels the card's runs, and a
hands-off card lets no step in.

**One seat for each card.** A step also waits while another step's agent is starting, live or stopping: one of another run (its node names the workflow) or
of its own run (its node names the step). A node's agent is stopped when the node closes, so the next one then starts. A run that was called never waits for the agents
of the runs above it. An agent that doesn't start frees the seat.

**An agent's own run is its tool.** A run that an agent on the card asked for, and the runs it calls, work under that agent's seat while the agent runs: their
steps don't wait for it and never stop it, and they take turns among themselves. The asking agent stays the card's agent: its terminal, Resume and messages
go to it, not to a step's agent. A run by anyone else waits, also between the steps of the tool run. When the asking agent has ended, the rules above hold.
Sindri records the asker when the run starts and never takes it from the payload.

**The guard** is the card's lock in the one `serve` process, not a database constraint. The constraint comes when launches write `card_stage_session`. After
a restart, a launch that is on record still counts, and one that was never recorded has no agent.

## 4. What a step shows after a restart

`recovery` on a node run (`GET /sindri/workflow-runs/{run}`), on the seat (seam 2) and on the card's run summary:

| Field | Values |
|---|---|
| `state` | `reconnecting`, `continuing`, `waiting-owner`, `needs-check`, `failed` |
| `try` | 0, 1 or 2 |
| `tries` | 2 (owner decision: red only after two failed tries) |
| `conversation` | `same`, `new` or null while not known |
| `since` | when Sindri lost the session |
| `nextAt` | when the next try starts, or null |
| `reason` | one line in plain words |
| `check` | for `needs-check`: `{what, found, question}` |

A missing `recovery` and `null` both mean: no recovery. A reader accepts both. `conversation`, `nextAt` and `check` are written as `null` when they are empty.

Words to show. All screens use these words:

| `state` | Text |
|---|---|
| `reconnecting` | Reconnecting to the agent |
| `continuing`, `same` | Continuing where it stopped |
| `continuing`, `new` | Continuing with a new agent. The old conversation could not be opened. |
| `waiting-owner` | Waiting for your answer. The agent starts again when you answer. |
| `needs-check` | Sindri stopped in the middle of this step. Did it happen? |
| `failed` | Tried twice. Needs you. |

The status of the node stays `running` in the first three states, so no list turns red. `needs-check` and `failed` are Needs You rows. Red is only for `failed`.
`continuing` on a card is not a stop: what #5989 (Continue button) and #5998 (terminal only) brought to main keeps its behaviour. The button shows only for `failed`.

## 5. A step that must not run twice

A block declares its `effect` in its manifest:

| `effect` | Meaning | After a cut |
|---|---|---|
| `read` | changes nothing outside | runs again by itself |
| `keyed` | the target takes a key, so a second call does nothing | runs again with the same key |
| `checked` | the block can look whether it already happened | looks first, then goes on or runs |
| `once` | nobody can tell | asks the owner: `needs-check` |

Default for a block without the field: `once`. A shell command (`command_gate`) is `once`, unless the node sets `effect: read`. Merge, push, open a PR, comment and Linear writes are `checked`. A model call is `read` with a cost: it counts against the run's budget again.

A step may only be stricter than its block, never weaker: `read`, `keyed`, `checked`, `once`, from least to most strict. The validator refuses a weaker word (`GRAPH-NODE-007`). The one exception is `command_gate`, whose step may say any of the four. A block that declares nothing is `once`, so until the engine PR gives it its word a step can only write `once` there. Declared so far: `prompt` is `read`, `notify` is `keyed`, `meta_gate_run` and `linear_move_state` are `checked`.

The edit operations set it too: `add_node` takes `effect`, `set_effect` changes it, and one batch that removes a node with an `effect` and adds the same id without one is refused. So is a `replace_node` that names no `effect` for a node that has one.

The field and these rules come first. The word of every other block and the `effect` of each step in a shipped template come with L3's engine PR. Until that PR nothing acts on `effect`. The default `once` for every block is not yet a statement about that block: no page may say that a block asks the owner after a cut.

L3's engine PR gives every block in the code and every step that needs it in a shipped template its `effect`. A check fails when a shipped template has a `command_gate` step without `effect`. The work team does the same for each board workflow it brings into the repo, and never works around it with a retry node.

A node may set `effect` too, beside `type` and `config`, not inside `config`. A workflow file may hold the field once the PR that adds it is on main. A build from before that PR refuses a node with an unknown field (`GraphNode.cs`, `JsonUnmappedMemberHandling.Disallow`). So going back past it needs the field taken out first. A `work` board workflow that merged before it names each effect in its PR text.

How many steps would still ask, if they are cut in the middle? Counted by reading the 14 templates on main, 107 steps:

| | Steps that ask |
|---|---|
| The field exists and nobody fills it in | 50 |
| After L3 | 2: `terraform apply` in `infra-gated-apply-v1`, and "save the document" in `linear-triage-to-spec-v1` |

The 7 board templates have none of the two. The other 57 steps are triggers, questions, conditions, loops and agent steps, which seam 4 covers. `terraform plan` is a command that sets `effect: read`. `notify` is `keyed`, with the run, the node and, inside a `for_each`, the item as its key. Not counted: the owner's own board workflows, because they are not in the repo yet. `work` counts them when it brings them in.

## 6. A good version of main

A good version is a commit of `main` that passed the full run on the Linux box. `linux` pushes a plain git tag on it: `good/<yyyymmdd>T<hhmm>Z`, for example `good/20261224T1140Z`. The time is UTC.

- **Newest good version:** the last name in `git ls-remote --tags origin 'good/*'`. Always ask the remote, because a tag can be deleted.
- **Does a good version hold my merge?** `git fetch --prune origin '+refs/tags/good/*:refs/tags/good/*'`, then `git tag --list 'good/*' --contains <merge commit>`. No output means not yet.
- **A version turns out bad:** `linux` deletes the tag and says so on State of main. A Sindri that already runs it stays there until the next good version. An update never goes to an older one.
- **On State of main**, `linux` writes `good` with the full sha and the counts (passed, skipped, failed). People read it, and so does the automatic update (L10): it takes a tag only when its commit is on `main` and its full sha is in such a comment.

The desktop app's automatic update (L10) takes the newest tag. The TestFlight release does not wait for a tag: the Mac publishes the newest main that builds there and passes the phone tests (owner decision).
How often: up to 4 times a day. After 24 hours without a new tag, `linux` opens an issue `[main] no good version for <n> h`.

## 7. The Mate drawer's server routes, and the terminal's first message

Routes: `GET /sindri/mate`, `POST /sindri/mate/restart?onlyIfStopped=&fresh=`, and the terminal route. `GET` and `POST /sindri/mate/messages` read the chat and send a message. All of it is on main: #5873, #5874, #6001 and #6053. The phone's chat is on main too (#6072).

All phone files are `mac`'s now.

These rules hold for every change of the Mate's routes:

1. The request takes both words by name, `OnlyIfStopped` and `Fresh`. Both were the first yes/no value, so a call could change its meaning without an error.
2. `onlyIfStopped` is checked inside the one start lock. A Mate whose agent ended counts as stopped.
3. "Can't tell" (`SND-MATE-008`) is never read as "no Mate". Otherwise a second Mate starts.
4. A restart runs to its end when the phone hangs up.
5. A paired phone gets `state` and `session` only. `note` never reaches it.
6. The Rex session is looked up with the label of its own home, or the build breaks.

New later, additive: `POST /sindri/mate/stop` (L5). A stopped Mate stays stopped.
The first message of every terminal stream gets `startedBySindri` (boolean), in the first commit of L16. `mac` needs it for #6008. A client that does not find the field treats it as unknown. It says who started the session, nothing else: `true` does not mean that the size can change. A Rex block never changes its size.

The same message has `resizable` (boolean). It comes from the same decision as the resize itself, so the two cannot drift apart. The phone reads it for "Fit to phone":

| `resizable` | When | The phone |
|---|---|---|
| `true` | a `size` message resizes the window: a tmux session on Sindri's own server | "Fit to phone" works |
| `false` | a `size` message would not change the session: a tmux server that Sindri did not create, a Rex block, or a session you may only watch | the button is not shown |
| missing | an older Sindri | the button stays as before |

## 8. Shared files

The same table is in all three packets. This is the original.

| File | Owner | Rule |
|---|---|---|
| `Infrastructure/Ledger/Migrations/00NN_*.sql` | the merger | Work with the name `00NN_<topic>.sql` in the PR text. Take the next free number only in the last commit before the merge. After the merge the file never changes, comments included. |
| `Core/Views/ViewSchema.cs`, `ViewRowShapeTests.cs` | the merger | Take main's number plus 1 at the merge. Never two version steps in one PR. |
| `*/PublicAPI.Unshipped*.txt` | nobody | Only the five packages with `AwTrackPublicApi=true` have one (`.agents/rules/csharp-types-errors.md`). Merged by union. After a merge of main, build and fix what the analyzer names. |
| `Host/SindriJsonContext.cs` | linux | Closed for new types from L0 on. New types go in the context of your area: `SindriBoardsJsonContext.cs` (work), `SindriRemoteJsonContext.cs` (mac), `SindriEngineJsonContext.cs` (linux). Until L0 is merged: linux only. |
| `Core/Events/EventCatalog.cs`, `Core/SindriErrors.cs`, `Host/Mcp/FencePlan.cs`, `Ui/ViewModels/Labels.Actions.cs`, `Host/Commands/Usage.cs` | linux | Add your lines in a partial file of your area. If the class has none, make one. Touch the main file only with one line. |
| `SindriApiContract.cs` | the merger | Take main's version plus 1 at the merge. |
| Goldens (`commands/catalog.json`, `workflows-blocks/listed.json`, `tools-list/default.json`, `allowed-routes.txt`) | the merger | Never merge by hand. Take main's file, run with `AW_GOLDEN_UPDATE=1`, read the diff. |
| `src/Sindri/aot-smoke/expected.txt` | linux | Others change only the line their PR causes, and say so in the PR. |
| `docs/csharp/sindri.md`, `sindri-graph.md`, `sindri-launcher.md` | linux | Others put new text in their own page and add one link. |
| `docs/workflows/**`, `templates/workflows/**`, `Host/Catalog/BoardRows.cs`, `Features/Boards/**`, `Ui/**/Board/**` | work | Linux touches them only for seam 1 to 5 and for `stock/main-red.yaml`, in a PR that work has seen. |
| `Aw.Sindri.Host/Remote/**`, `Core/Remote/RemoteScope.cs` | linux | `mac` may add the rows `PUT` and `DELETE /app/push`; a device changes only its own row. Linux reads that PR. |
| `Features/PhonePush/**`, `Infrastructure/PhonePush/**` (new) | mac | Two nullable columns on `paired_devices` are fine. The migration follows the first row of this table. |
| `BoardSignature.cs` | work | A new card field must be added here, with a test. A field that is missing here stays old on the screen. |
| `docs/ios/**`, `Ui.Phone/**`, `Ui.iOS.Host/**`, `scripts/ios-*`, `scripts/mac/**` | mac | - |
| `Ui/**/Mate/**`, `Ui/**/Terminal/**`, `Workflows/**`, `Features/Launching/**`, `Infrastructure/Launch/**` | linux | - |
| `AGENTS.md`, `docs/testing/bash-suites.md`, `.env.example` | nobody | One new line beside its neighbours. Never reflow. |
| Service registration files | nobody | One new line at the end of your area's block. |
| `deps.yaml`, `packages.lock.json` | the merger | Take main's file and generate again. |
| `global.json`, `Directory.Packages.props`, `.editorconfig` | linux | Ask first. |
| `scripts/install-cs.sh`, `setup.sh`, `.github/workflows/**` | linux | Ask first. `ios-*.yml` is mac's. |

When two PRs meet in a file of this table, the one that is merged second does the work.

`sindri remote status --json` gets `updating` (yes or no) and `since` from L10. The command reads `<home>/update.json` itself, so it answers while Sindri is down. An entry older than 15 minutes reads as not updating. Until L10 the fields are missing, and a client treats that as unknown.

## 9. The five numbers of each week

| Question | Answer |
|---|---|
| Who records | Each team, for its own board. The session that picks the team's next work does it each Monday. |
| Where | The comment `week` on the Main issue (protocol, section 7). Numbers only, no titles. `linux` then copies the numbers of all teams into the table at the end of that issue, with "?" for not measured. |
| With what | `sindri board numbers <board> --since 7d --public` (work, its PR 15). Until that is on main: `sindri wf runs`, `sindri ledger` and `gh issue list`, by hand. Finished cards and rescues say "not measured" until then. |
| What linux adds | The event `workflow.run.continued` with `by: person` or `by: sindri` (L2). A step that Sindri continued by itself is not a rescue. |
| Not known | Write "not measured". Never a guess. |

## 10. Run a workflow as a tool

The MCP tool `workflow_call` (issue 6774). The full rules are in [the graph page](../../csharp/sindri-graph.md#running-a-workflow-as-a-tool-workflow_call-issue-6774).

| Question | Answer |
|---|---|
| Takes | `workflow` (slug), `inputs` (object), `requestId` (1 to 128 characters), `waitSeconds` (1 to 240, default 45; a client's own limit of 60 seconds by default may end a longer wait, and the same `requestId` goes on). |
| Answers | `run`, `status` (`succeeded`, `failed`, `asks`, `running`), `result`, `error`; `asks` with the questions and who answers; `outcome` when the work was not done. |
| Declaring inputs | The `manual` step: `"inputs": {"pr": "number", "note": "string?"}`. |
| Declaring the result | The spec's `result`, else its one end node. When the only output of that node is `result`, the answer is that value; else it is the outputs object. |
| Who called | The run's trigger `by`, and the call's repo in `call.repo`. The stored trigger also has `call.requestId`. |
| The card | `launchCard` is set when a graph run of a card started the calling session, or when the session is a card's own agent. That is the card's first agent, a resume of an agent of the card (by a wake or by a person), or an agent a person opens on the work item that exactly one card holds. The calls must name the launch (Cursor's and an unsandboxed Antigravity's don't). A link alone (`agent_bind`, `board_card_link`) gives no `launchCard`. Such a run for another card, or for a hands-off or removed card, is refused (`SND-BOARD-003`). |
| Whose `requestId` | The caller's own, also after a resume, when the session's calls name its launch. Sessions whose calls carry no launch share their ids within one repo: ones that Sindri did not start, and Cursor and unsandboxed Antigravity sessions. |
| After `asks` | A person answers. Stop calling until then. A repeated call on an open question waits `waitSeconds` before it answers `asks` again. |
| A check (work's `passed` and `reason`) | End the graph in a `code` node that returns `new JsonObject { ["passed"] = errors == 0, ["reason"] = $"{errors} errors" }`. The answer has `result.passed` and `result.reason`, because the only output of a `code` node is `result` and `workflow_call` answers that value itself. |
| Refusals | `SND-GRAPH-147` your id reused with another call, `148` wrong inputs, `149` busy, nothing started. |

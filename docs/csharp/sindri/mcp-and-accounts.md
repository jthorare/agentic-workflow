# Sindri (C#) — MCP tools and accounts

Part of the [Sindri C# contract](../sindri.md).

## MCP tools (API P8)

`/sindri/mcp` (one stateless Streamable HTTP endpoint, `Aw.Sindri.Host/Mcp/`) serves the `context_*` tools (docs/csharp/sindri-context.md S-1M) and these ten `sindri_*` tools. Every call runs as `session:mcp`; the `sindri_*` tools answer for every repo, as the same call does for a human, and only the `context_*` and graph tools need the repo named by `X-Sindri-Repo` (owner decision q93, 2026-10-23). Each tool binds its arguments (`McpArguments`), calls one service of the same decorated chain the HTTP route uses, fences the result and summarises it; no logic lives in the endpoint. `tools/list` returns 28 tools in this order: the seven `context_*`, then the ten `sindri_*` below, then the six `connection_*` and the five `memory_*`.

| Tool | Arguments | Same as | Kind |
|---|---|---|---|
| `sindri_status` | none | `GET /status` | query, `readOnlyHint` |
| `sindri_queue` | none | `GET /queue` | query, `readOnlyHint` |
| `sindri_item` | `itemId` (an `ITM-` id or a tracker alias) | `GET /items/{itemId}` | query, `readOnlyHint` |
| `sindri_item_timeline` | `itemId`, `after?` (integer, 0 or more) | `GET /items/{itemId}/timeline` | query, `readOnlyHint` |
| `sindri_pending_decisions` | `itemId?` | `GET /decisions?pending=true` | query, `readOnlyHint` |
| `sindri_job` | `jobId` | `GET /jobs/{jobId}` | query, `readOnlyHint` |
| `sindri_request` | `kind` (`rescope`, `add-task`, `note`, `handback`), `text` (1 to 65,536 characters), `itemId?` | `POST /requests` (`FileRequest`) | request, `readOnlyHint: false`, `destructiveHint: false` |
| `sindri_todos` | `state?` (`open` default, `done`, `all`) | `GET /todos` | query, `readOnlyHint` |
| `sindri_todo` | `action` (`add`, `change`, `done`, `reopen`, `remove`, `restore`; and since Ph3b `keep`, `keepUndo`, `holdApply`, `holdRestore`, `holdUndo`, `noteImport`), `id` (every todo action but `add`), `version?` (`change` needs it), `text`, `due?` (`YYYY-MM-DD`; `""` clears it), `links?`, `clientId?` (`add`), `side` (`keep`: `sindri` or `obsidian`), `noteHash` (`holdApply`, `holdRestore`), `vault` and `note` (`noteImport`), `expectOpen?` (`noteImport`; left out, it is a dry run that writes nothing) | `POST /todos`, `/todos/{id}/change`, `/done`, `/reopen`, `/remove`, `/restore`, `/todos/{id}/keep`, `/todos/{id}/keep/undo`, `/todos/note/hold/apply`, `/todos/note/hold/restore`, `/todos/note/hold/undo`, `/todos/note/import` | request, `readOnlyHint: false`, `destructiveHint: true` |

There is no decision, desk, protected, job or step-report tool, and no `sindri_context` (use `context_query`): a session decides with `sindri decide`, asks for a change through `sindri_request`, and `McpSurfaceTests` (`tests/Aw.Architecture.Tests`) fails the integration lane if the MCP namespace references any command but `FileRequestRequest`, the connection commands and the three todo requests (`AddTodoRequest`, `ChangeTodoRequest`, `MarkTodoRequest`: the six todo writes, request class, todo spec D2), a challenge answer or the launch secret. Results are the route's body: an id that isn't an id is `SND-CLI-003`, an item or job of another repo is `SND-ITEM-404` / `SND-JOB-404`, a request over its caps `SND-REQ-001` / `SND-REQ-002`.

**Fencing.** `structuredContent` is the HTTP body with the free-text fields below wrapped by `UntrustedFence.Wrap` (source and author as listed) and `"trust": "untrusted"` added to the object that holds each one (`McpFencing` over the serialized body, per `FencePlan`). The HTTP routes are unchanged. Fencing the strings of a job `result` is a provisional owner default ("fence all free text", 2026-10-16), reversible by deleting its `FencePlan.Job` field. A path may end in `[]` for an array of strings. The text block carries ids, states and counts only, never record text.

| Tool | Fenced fields | Source | Author |
|---|---|---|---|
| `sindri_queue` | `groups[].items[].title` | `sindri:item` | none |
| `sindri_item` | `title`, `body` | `sindri:item` | `createdBy` |
| `sindri_item_timeline` | `entries[].line` | `sindri:timeline` | the entry's `actor` |
| `sindri_pending_decisions` | `decisions[].question`, `.note`, `.notice`, `.cleared`; `questions[].question`, `.details` | `sindri:decision` | `filedBy` (question), `decidedBy` (note) |
| `sindri_job` | `summary`, every string inside `result` (any depth; numbers, booleans and nulls stay), `progress[].line` | `sindri:job` | `startedBy` for `summary` and `result`; none for `progress[].line` (a line carries no author) |
| `sindri_todos` | `todos[].text` (and a conflict's `sindri.text` and `obsidian.text`) | `sindri:todo` | `lastBy` (the conflict's two texts have none) |
| `sindri_status`, `sindri_request`, `sindri_todo` | none (`sindri_todo`'s answer holds ids, a version and a date; `FencePlan.TodoWrite` fences an echoed `text` should one appear) | | |
| `sindri_todo` `keep`, `keepUndo` | `todo.text` (and a conflict's `sindri.text` and `obsidian.text`): the pick answers the todo in the list's shape, so it uses `FencePlan.OneTodo` | `sindri:todo` | `lastBy` |
| `sindri_todo` `holdApply`, `holdRestore`, `holdUndo`, `noteImport` | none (counts, a state word and fixed reasons, never todo text) | | |

**Headers.** `UseMcpCaller` removes every `X-Sindri-*` request header except `X-Sindri-Repo`, then sets `X-Sindri-Client: mcp`; a caller, terminal, token, read-your-writes (`X-Sindri-After`) or launch-secret header can't ride an MCP call, and any `Origin` is `SND-API-008`.

**Read-your-writes.** `X-Sindri-After` isn't honoured on MCP, so `sindri_request` and `sindri_todo` (its six writes; a pick or the import answers with the row or the counts and doesn't wait) wait for the views to reach their own write (at most 2 seconds, `SindriTools.WaitForViews`, which a test holds equal to the `ReadYourWrites.Limit` the HTTP routes wait; the Host root depends on the Mcp namespace, so it can not read that constant) before answering; a `sindri_pending_decisions` right after it lists the new decision. On a timeout it still answers success, with "views catching up" in the text.

**The endpoint's own refusals** (shared by the `context_*` and `sindri_*` tools; every tool error is `isError` with `McpToolError {code, message}`, text `<code> <message>`):

| Code | Kind | Meaning |
|---|---|---|
| `SND-CONTEXT-021` | Invalid | The call has no `X-Sindri-Repo`, and the tool reads one repo's map (the `context_*` and graph tools, and `sindri_request` without an `itemId`; the other `sindri_*` tools answer for every repo; a registration always writes it) |
| `SND-CONTEXT-022` | Invalid | An argument of the wrong type, a missing required one, an unknown one, or an enum value outside the schema |
| `SND-CONTEXT-023` | NotFound | Unknown tool (`sindri_decide` and every other absent tool) |

**Goldens.** `tests/Aw.Sindri.Tests/Golden/Mcp/<tool>/<scenario>.json`, plus `tools-list/default.json` (names, schemas, annotations; descriptions may be reworded and the golden re-recorded) and `errors/`. They sit outside `Golden/Api`, so the UI contract test doesn't enumerate them. The AOT smoke (`src/Sindri/aot-smoke`) lists the 28 tools and calls `sindri_queue`, `sindri_request`, `sindri_item` (`SND-CLI-003`) and `sindri_decide` (`SND-CONTEXT-023`); its profile names the repo `smoke`.

## Accounts step (first-run spec §4.2, decisions 13-15a)

`POST /sindri/setup/accounts/{provider}` (`ConnectAccount`) and `DELETE /sindri/setup/accounts/{provider}` (`DisconnectAccount`) are desk commands; the owner or a session may call them. Only `github` is built; `linear` and `slack` come with their sign-ins.

The answer of both routes is one shape (`ConnectAccountResponse`); a field that doesn't apply is null:

| Field | When | Meaning |
|---|---|---|
| `provider` | always | `github` |
| `state` | always | `connected`, `code`, `token-needed` or `disconnected` |
| `userCode` | `code` | the code the owner types at GitHub, such as `ABCD-1234` |
| `verificationUri` | `code` | the page to type it on (`https://github.com/login/device`) |
| `expiresAt` | `code` | when GitHub stops taking the code (from its `expires_in`) |
| `reason` | `token-needed` | `SND-SETUP-014` (no client id, a wrong one, or an app with no Device Flow) or `SND-SETUP-013` (GitHub refused the app) |

What the POST does, in order:

1. With a gh login (`gh auth status --hostname github.com` passes), it sets `review.credential` to `command:gh auth token --hostname github.com`, writes the `github:gh` connection holding the same command, removes `setup.skipAccounts` and answers `connected`. No token is copied or stored. The first write creates the profile.
2. With no gh login, it picks the client id (`setup.oauth.github`, else the preset's shipped `clientId`). With none it answers `token-needed` with `SND-SETUP-014`.
3. It asks GitHub for a device code and answers `code` at once. A background poll then asks GitHub at its `interval` (slower after `slow_down`), with one last poll at the expiry. One sign-in runs at a time: a new POST ends the poll before it.

How the background poll ends (none of these changes the answer already sent; the app follows the connection events and `GET /sindri/setup`):

| End | What is written |
|---|---|
| GitHub says yes | the token, through the secret store only, as the OAuth connection `github:default`; `connection.signed-in`; `setup.skipAccounts` removed. `review.credential` stays unset: the forge's default `AW_FORGE_TOKEN` falls back to the connected github row |
| the code expired (`SND-CONN-003`) | nothing; logged by code |
| the owner denied (`SND-CONN-009`) | nothing; logged by code |
| GitHub refused the app or the client id (`SND-SETUP-013`, `-014`) | nothing; logged by code |
| cancelled (the DELETE, or a newer POST) | nothing, and nothing logged |

The DELETE ends a sign-in in progress, removes the `github:gh` and `github:default` connections (the device token first, then the row, then `connection.removed`), removes `review.credential` only when it is the gh command, and answers `disconnected`. A GitHub connection added by hand on the Connections page stays. The device code and the token never reach a response, an event, the profile, a log or an error.


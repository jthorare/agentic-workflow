# Aw.Forge (C# build)

`Aw.Forge` is the forge port (PR babysitter spec `docs/superpowers/specs/2026-10-15-sindri-pr-babysitter-docs-sync-design.md` §10.2; PB10, CFG-13, W27). Recipes, blocks and Sindri's services reach a code forge only through `IForge`; nothing in a recipe names GitHub. It is a tier-1 package with no Features project (the spec lists none: the port is called directly by Sindri's services and effects, so there is no slice to host). Sindri reaches it through its own `IPullRequests` port (see "Sindri's port" below).

## Layout

| Project | Holds |
|---|---|
| `Aw.Forge.Core` | `IForge` and `IForgeSeed`, the DTOs (`PullSnapshot`, `ForgeThread`, `PushRequest`, ...), `ForgeRef.Parse`, `ForgeHosts`, `ForgeCredentialSpec`, `ForgeMarker`, `ForgeErrors` |
| `Aw.Forge.Infrastructure` | `GitHubForge` (REST and GraphQL over `HttpClient`), `FileForge` (a JSON world under a directory), `GitPusher`, the two credential sources, registration |
| `Aw.Forge.Host` | `aw-forge-fake`, the CLI over the file adapter (and, for reads, GitHub) |
| `Aw.Forge.Testing` | `FakeForge` (the in-memory world), `ForgeReadContract`, `ForgeContract`, `ForgeWorlds` |

## The port

| Member | Meaning |
|---|---|
| `Parse(link)` | A pull request link to a `ForgeRef`; refuses, naming the part, a link that is not https, carries credentials or a port, or whose host is not allowed. Sends nothing |
| `GetPull`, `GetPullDigest` | The snapshot (status, draft, base, head, mergeable, review decision, checks) and the poller's cheap digest with a version that changes when the pull changes |
| `ListThreads` | Threads, review bodies and top-level comments, oldest first across all three kinds (by `CreatedAt`, then `Key`), with association, bot, resolved and outdated flags, the line an inline thread sits on, when it was written and last edited, and its link. The GitHub adapter reads every page of the thread flags, the inline comments, the reviews and the top-level comments (100 a page, 30 pages at most each). `Reply` reads the same lists the same way when it looks for its marker. A thread count that differs from the forge's `totalCount` is read once more, and two reads with the same threads are trusted. A page that fails, a cursor that repeats, pages past the limit or two reads that disagree is an error (`AW-FORGE-007`, or the transport's code), never a shorter list: a thread with no flag would read as open. Text from the forge is untrusted |
| `Self` | The login the credential acts as: GitHub reads `GET /user` once and keeps it; the file adapter answers `AW_FORGE_LOGIN` (default `sindri`) |
| `CheckLog` | A check's log tail, capped at `ForgeLimits.LogExcerptCharacters` and scrubbed |
| `Reply`, `React` | One reply or reaction per idempotency marker (`ForgeMarker`); a second call with the marker returns `AlreadyDelivered` and sends nothing |
| `Push` | An explicit sha to the profile's URL with a lease on the branch tip: `Pushed` or `HeadMoved` |
| `FindPull`, `OpenPull`, `UpdatePull`, `Retarget` | Open, find (by head branch, author and marker), edit and re-point a pull request |
| `Merge` | `Merged`, `Blocked` (with the forge's reason) or `HeadMoved` when the head is not the expected sha |
| `ListOpenHeads` | A repository's open pull requests with their head branch, head repository, draft flag and opening time, so a caller with many branches asks once. The GitHub adapter reads 100 a page and 20 pages at most, and says nothing when more are left |
| `RerunChecks`, `DefaultBranch` | Re-run failed checks of a commit: the answer says how many it took and names each one the forge refused, with its words; all refused is an error. A repository's default branch |

`IForgeSeed` (file adapter and `FakeForge` only) seeds a world for tests and proofs: threads, check states and out-of-band head moves.

### Hardened push

`GitPusher` pushes from a fresh empty bare git directory that borrows the repository's objects, so nothing in the repository's own config (credential helpers, `core.sshCommand`, `url.*.insteadOf`, hooks) reaches git. System and global config are off, `core.hooksPath` is `/dev/null`, `--no-verify` is set, the credential travels in `GIT_CONFIG_*` environment variables (never an argument), and the lease is `--force-with-lease=refs/heads/<branch>:<sha>` (an empty lease means the branch must not exist). A refusing `pre-push` hook in the worktree and a repo-local `url.*.insteadOf` therefore have no effect. A stale lease is `HeadMoved`; any other git failure is `AW-FORGE-008` with a scrubbed, capped tail of git's output.

## Adapters

| Adapter | Selected by | Use |
|---|---|---|
| `github` | `AW_FORGE_ADAPTER=github` (profile `workflow.forge.adapter: github`) | github.com and GitHub Enterprise (`https://<host>/api/v3`), a bearer token, one re-ask of the credential on a 401 |
| `file` | `AW_FORGE_ADAPTER=file` (the default) | A JSON world under `$AW_STATE_DIR/forge/file`, with a lock file; real git for a push. Tests and proofs |
| `FakeForge` | `ForgeWorlds.Fake()` in `Aw.Forge.Testing` | The same rules over an in-memory store; a push is simulated. Not shipped in the production assemblies |

Every adapter refuses a host outside `AW_FORGE_HOSTS` with `AW-FORGE-002` before any store access or request.

### Reads that GitHub does not count

GitHub does not count a request that it answers with 304 ("not changed"). The `github` adapter keeps the last good answer of each GET with its ETag, and sends that ETag in `If-None-Match`. It uses the kept answer only after a 304, so it still asks GitHub each time and shows a change at once.

- The kept answers belong to one credential and one address. Another credential empties the store.
- The store holds 64 MB at most, and 8 MB for one answer. The answer that was unused the longest goes first.
- The reads that decide an act neither use nor keep an answer: every strict read of `Observe` (the review readiness), and the reads before the write in `FindPull`, `SubmitReview`, `Reply` and `RerunChecks`. `Merge` reads nothing: GitHub checks the head that it names.
- A write, a GraphQL query and a streamed log keep nothing. An error is returned as an error. A refusal such as 403 or 404 also removes the kept answer.
- A full last page of a list is read again each time. When a page is added after it, only the `Link` header changes, and a 304 has no `Link` header.

The store is `KeptAnswers<T>` in `Aw.Kernel`. Sindri's `GitHubClosedIssueReader` uses its own instance of 8 MB.

## CLI

```bash
dotnet run --project src/Forge/Aw.Forge.Host -- <command> [options]
```

| Command | Meaning |
|---|---|
| `parse <link>` | Parse a pull request link |
| `open --repo <host/owner/name> --head <branch> --base <branch> --head-sha <sha> --title <text> [--body <text>] [--draft]` | Open a pull request |
| `pull <link>` | Print the snapshot |
| `threads <link>` | Print the conversation |
| `observe <link>` | Print the strict, read-only reading for a readiness decision (issue 5222). It reads every page of threads, reviews, comments and checks at the pinned head. It reads the base branch's required checks. It reads the target before and after. `complete` is true only with no `gaps`. Each gap names its kind (`PageLimit`, `ForeignContinuation`, `TargetMoved`, `PolicyUnknown`, `Unsupported` ...) and its source. Exit 0 whenever it read something. The file adapter reports the repository id, merge base and policy as `Unsupported` until a test seeds them (`IForgeSeed.SeedObservation`) |
| `seed thread <link> --author <login> --body <text> [--kind thread\|review\|comment] [--association <text>] [--path <file>] [--bot]` | Seed a thread (file adapter) |
| `seed checks <link> --state none\|pending\|passing\|failing [--failing <name,name>] [--passed <n>] [--pending <n>] [--runs <name:conclusion[:app],...>]` | Seed the head's checks (file adapter); `--passed` and `--pending` set the counts the summary reports (default 0); `--runs` sets the check runs `Get` returns in `checks.runs`, each on the pull's head (`build:success:github-actions,lint:failure`; the app is optional) |
| `seed files <link> --from <file.json> [--cap-reached]` | Seed the changed files and their texts (file adapter); `--from` is a camelCase JSON list, `--cap-reached` makes `Files` report the file cap was hit |
| `seed advance <link> --sha <sha>` | Move the head out of band (file adapter) |

`seed files` example (`text` is the file at the head, `baseText` at the base, null for a binary file):

```json
[{"file":{"path":"src/a.cs","previousPath":null,"status":"Modified","additions":2,"deletions":1,"patch":"@@ -1 +1,2 @@"},"text":"class A;","baseText":"class Old;"},
 {"file":{"path":"logo.png","previousPath":null,"status":"Added","additions":0,"deletions":0,"patch":null},"text":null}]
```

On GitHub, `Get`'s check totals (`failing`, `passed`, `pending`) count every page of check runs plus the commit statuses (`/commits/{sha}/status`, an `error` state reads as `failure`; a 404 there means no statuses), and `checks.runs` lists them one by one.

The checks summary of a snapshot (`pull`) is `{state, sha, failing, passed, pending}`: `failing` names the failing checks, `passed` counts the successful, neutral and skipped ones, `pending` the queued, in-progress and pending ones (GitHub counts them from the check runs; the file adapter reports what `seed checks` set, a re-run turns the failed checks into pending ones, and a new head resets both to 0).

Each command prints one JSON document on stdout. Exit codes: 0 ok; 1 invalid input or not found (`error: ... (AW-FORGE-NNN)` on stderr); 2 usage; 3 refused or the forge unavailable (`refused: ... (AW-FORGE-NNN)`).

## Errors

| Code | Kind | Meaning |
|---|---|---|
| `AW-FORGE-001` | invalid | A link, ref or request failed validation; the message names the part |
| `AW-FORGE-002` | forbidden | The host is not in the allowed hosts; nothing was sent |
| `AW-FORGE-003` | forbidden | The credential is missing, expired or rejected |
| `AW-FORGE-004` | not found | No such pull request, repository, thread or check |
| `AW-FORGE-005` | unavailable | The forge or the network is unavailable (transport failure, timeout, HTTP 5xx) |
| `AW-FORGE-006` | rate limited | HTTP 429, or a 403 with no rate limit left, a `Retry-After`, or a message that names a secondary rate limit |
| `AW-FORGE-007` | invalid | The forge refused a well-formed request |
| `AW-FORGE-008` | unavailable | git could not push (not a lease refusal, which is `HeadMoved`) |
| `AW-FORGE-009` | forbidden | The forge refused this request for the repo: an HTTP 403 that is not a rate limit (the credential itself was accepted) |
| `AW-FORGE-010` | forbidden | GitHub answered 403 with an `X-GitHub-SSO` header: the organization has not authorized this credential for SAML SSO |

## Configuration and credentials

| Variable | Meaning |
|---|---|
| `AW_FORGE_ADAPTER` | `file` (default) or `github`; anything else fails at composition (exit 2) |
| `AW_FORGE_HOSTS` | Comma list of allowed hosts; default `forge.test` (file) or `github.com` (github) |
| `AW_FORGE_CREDENTIAL` | `env:NAME` or `command:<argv>`; default `env:AW_FORGE_TOKEN` |
| `AW_FORGE_TOKEN` | The token the default `env:` source reads |
| `AW_FORGE_GITHUB_REPO` | `owner/name` of the scratch repository for the heavy-lane contract |
| `AW_FORGE_GITHUB_WRITE` | `1` to let the heavy lane also run the write contract (it writes branches and a pull request) |
| `AW_STATE_DIR` | Root of the file adapter's world (`forge/file`) |

In Sindri the same three settings are the profile's `workflow.forge.adapter`, `.hosts` and `.credential` (`docs/csharp/sindri-profile.md`); they are re-approved like any profile change. The credential itself is never in the profile.

- A credential is bound to one host (spec 10.2): both sources hand out nothing for a host other than the one they were built for, and the `github` adapter accepts exactly one host in `AW_FORGE_HOSTS` (more is refused at composition, exit 2), so one token never reaches a second host. Several hosts means several adapters, each with its own credential, when that is needed.
- `env:NAME` reads a long-lived token from the variable on each call.
- `command:<argv>` runs the program (split on spaces, no shell, 30 s limit) and reads a bare token or JSON `{"token": "...", "expiresAt": "..."}`. A token with an expiry is cached until five minutes before it; a bare token for five minutes. A 401 drops the cache and runs the command once more, so a one-hour App token from the owner's launcher outlives no babysitter.
- A token is never written to a log, an error or a result: failures say that the credential command failed, or name the variable, never the value; GitHub text and git output pass through `Aw.Redaction` first. Agent Steps never hold a credential; only Sindri's services and effects do (PB11, LN-LCH1).

## Tests

| Lane | What |
|---|---|
| unit | `ForgeContract` over `FakeForge`; `GitHubForge` over a scripted `HttpMessageHandler` (URL, bearer header, an unlisted host sends nothing, 401 refresh once, 403/404/429/5xx mapping, pagination, merge outcomes, kept answers by ETag); `ForgeRef.Parse`; credential specs and the env source; the host's DI validation |
| integration | `ForgeContract` over `FileForge` in a temp directory; `GitPusher` against a local bare repository (lease, stale lease, new-branch lease, ignored `pre-push` hook, ignored `url.insteadOf`, `AW-FORGE-008`; the credential header reaching git through a `file://` push and appearing in no output); `GitHubForge.Push` through a git shim (header in the environment, none in an argument); `CommandCredentialSource` caching with `FakeTimeProvider` |
| heavy | `GitHubForgeContractTests`: the read side of the contract against a real scratch repository; `GitHubForgeWriteContractTests`: the write side (push with a lease, open, find, reply and react once per marker, update, retarget, merge) |

### The owner's heavy-lane GitHub check

GitHub cannot be seeded from the outside, so the real adapter is proven by the owner, once per box, against a scratch repository (never a work repository):

1. Create a scratch GitHub repository with at least one open pull request, and a token that can read it.
2. `export AW_FORGE_GITHUB_REPO=<owner>/<name> AW_FORGE_TOKEN=<token>` (or set them in the shell that runs the tests; the test never prints them).
3. `dotnet test --project tests/Aw.Forge.Tests --filter-trait "Lane=heavy"` (under a heavy-job slot: `scripts/heavy dotnet test ...` where the lock is in use).

Without both variables every heavy test skips and nothing is sent. With them the read side runs on the real API: an unlisted host sends no request, link parsing, a missing pull is `AW-FORGE-004`, the repository's default branch, and `FindPull` with no match.

The write side is a second test, `GitHubForgeWriteContractTests`, and runs only when `AW_FORGE_GITHUB_WRITE=1` is also set, because it writes to the repository. Use a scratch repository you do not mind writing to (the token needs contents and pull-request write). It clones the repository, pushes two branches (`aw-forge-contract-<time>` and `...-base`), opens a pull request from the first, finds it by marker, replies and reacts twice with one marker each (the second is `AlreadyDelivered`), pushes a second commit on a lease (`Pushed`, then `HeadMoved` for the stale lease), updates the title, retargets to the other branch and back, tries a merge on a stale head (`HeadMoved`) and then on the current head (`Merged`, or `Blocked` when the repository's rules say so). Both branches are deleted at the end, which closes the pull request if it did not merge. The same cases run against the fake and file adapters in `ForgeContract`, and GitHub's transport and error mapping also have stubbed-HTTP unit tests. The write test has not yet run against a real repository; the first owner run is its first proof.

## Sindri's port

Sindri does not hand `IForge` to its steps and effects. `Aw.Sindri.Core.Forge.IPullRequests` is Sindri's own port, with Sindri's records (`PullView`, `PullChecks`, `PullPush`, `FindPull`, `OpenPull`, `OpenedPull`) and no `Aw.Forge` type in Core or Features. Its members are `Get`, `CheckLog`, `Push`, `PushBranch`, `RerunChecks`, `Find`, `OpenHeads` (what the board sweep uses), `Open`, `Update`, `Threads` (oldest first, with each thread's time, line, edit time and link), `Self` (the login Sindri acts as), `Merge`, `Reply` and `React` (and `Retarget` and `DefaultBranch`, which `effect.pr.merge-docs` uses to move a docs PR off its merged base); `Find`, `PushBranch` and `Open` also serve `effect.pr.create-stacked`, whose lease is `PushBranch`'s; every one answers a `Result<T>` and never throws.

The adapter lives in `Aw.Sindri.Host/Forge` (the one project that references this package):

- `ForgePullRequests` maps the port onto `IForge`. `Get` is `GetPull` alone, and `Threads` is `ListThreads`: reading every thread can take over 30 s, so only a caller that needs the threads asks for them (#5604). `pr_wait` calls both and counts the unresolved `Thread` comments itself. `Push` pushes to the pull request's own repository on the host the link names, never to the worktree's remote, and refuses a head on a fork; a push the remote turns away (`AW-FORGE-008`) is the outcome `Rejected`, a lost lease is `HeadMoved`. `Open` adds the marker to the body with `ForgeMarker.Append`, and `Find` matches it, so a retried effect finds the pull request it opened.
- `ConfiguredPullRequests` is what Sindri registers. Each call reads the approved profile's `workflow.forge` block and builds the adapter it names once (`file` or `github`, `hosts`, `credential`, with the choices `aw-forge-fake` makes), so approving a profile switches the forge without a restart.
- `NoForgePullRequests` answers `SND-FORGE-001` for every call when the block names no adapter.

Forge errors become `SND-FORGE-002` (a host outside the list, a missing or rejected credential, input the forge refuses), `SND-FORGE-003` (no such pull request), `SND-FORGE-005` (`AW-FORGE-009`: the forge refused this one repo), `SND-FORGE-006` (`AW-FORGE-010`: the organization needs the token authorized for SSO) or `SND-FORGE-004` (unreachable, rate limited, push failed); the forge's own code leads the message. `PullRequestsContract` (in `Aw.Sindri.Testing`) runs over `FakePullRequests` and over `ForgePullRequests` on the file forge.

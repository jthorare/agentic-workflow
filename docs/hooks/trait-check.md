# Trait check

The rule that points here: `.agents/rules/hooks-protocol.md`.

`trait-check` checks a repo's **traits** against what an agent changed. A trait is one rule per file. It lives in `<repo>/.agents/traits/<name>.yaml`, which is shared, or in `~/.agentic-workflow/traits/<repo>/<name>.yaml`, a private draft overlay that wins when the names match. `<repo>` is the main checkout's directory name, so worktrees share the overlay.

```yaml
version: 1                                       # file format version; only 1 is read
name: no-raw-sql-in-handlers                     # kebab-case; must match the file name
subject: RPC handlers
requirement: Handlers call a repository; they never build SQL themselves.
purpose: Keeps queries reviewable and testable in one place.
applicability: Files that define RPC handlers.   # optional
guidance: Move the query into the slice's repository. # optional, shown as "Fix:"
context: Examples and sources for the judge.     # optional
paths: ["src/**/*.Host/Endpoints/**/*.cs"]         # optional globs; omitted = every file
trigger: '(?i)\b(select|insert|update|delete)\b' # optional regex; the chunk must match it or the trait isn't asked
severity: block                                  # block | warn
```

`judge trait-check` diffs the change (untracked files included) and asks Jev (TypeSafe System One, key `TYPESAFE_API_KEY` env or keychain `agentic-workflow-typesafe`) one choice question per trait per diff chunk: compliant, violation, not-applicable, or inconclusive.
- **PostToolUse** (edit tools): the edited files vs HEAD, `p(violation) ≥ 0.6`, any severity. Exit 2 sends the findings back as feedback. Each file is judged in **its own repo** (git run from the file's directory, or its nearest existing parent), against that repo's traits and overlay, so a session started in repo A that edits repo B by absolute path gets B's traits. A file in no repo is ignored. A finding in another repo names its file by absolute path.
- **Stop**: the branch vs its merge base with `origin/main`, `p ≥ 0.8`, `severity: block` only, for the working directory's repo **and every other repo this session edited files in**. The hook passes the host's `session_id` as `--session`; each edit appends its repo to `~/.agentic-workflow/judge/trait-check/sessions/<session_id>.repos`, and Stop reads it back. Exit 2 makes the agent continue once (`stop_hook_active` exits 0).
- A `trigger` (optional, .NET regex, multiline, 1 s timeout) is matched against each diff chunk (hunk header and lines) or scanned file before the trait is asked about it; no match skips the trait for that chunk with no Jev call. A run's skips are one line `{"event":"trigger-skipped","mode","count","traits":{name:n}}`. An invalid trigger logs `{"event":"trait-trigger-invalid","trait","file","error"}` and the trait is judged as if it had none.
- Verdicts are cached in `~/.agentic-workflow/judge/trait-check/verdicts.sqlite` for 7 days (at most 100,000). The key is the trait file's bytes, the question, the chunk's path and text (hunk line numbers left out), and the Jev model id, so Stop's re-check of an unchanged branch asks Jev only about what changed. A hit is logged as an assessment with `cached: true`; every assessment carries `hash` (the chunk's hash, 16 hex). A failed or `jev-unavailable` call is never cached, and the cache isn't read when Jev is excluded. A run logs `{"event":"verdict-cache","mode","hits","misses"}`.
- A file opts out of a trait with `// trait-ignore-file <name>: <reason>` in its leading comment block.
- A repo with no traits costs one `git rev-parse`. Jev being down or the key missing fails open (`jev-unavailable`). Every hook assessment is logged to `~/.agentic-workflow/judge/trait-check/log.jsonl`, and so is every repo or file the check passed over: `{"event":"skipped","mode","repo"|"path","reason"}` with reason `not-in-a-repo`, `no-traits`, `no-file-in-scope` (no edited file matches a trait's `paths`), `no-change-in-scope` or `operation-in-progress` (a merge or rebase).
- **Scan** (by hand, not a hook): `judge trait-check --scan [--path <pathspec>...] [--trait <name>...]` judges whole tracked files as if newly added, to find existing debt. It reports both severities at `p ≥ 0.8`, one JSON line per finding on stdout, and logs no assessments.

Install with `aw-hook install --packs trait-check --provider claude|codex|cursor` (`--uninstall` to remove it). `setup.sh` never runs this lever.

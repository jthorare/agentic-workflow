---
name: new-slice
description: Add one use case (a slice) to an existing C# package, red first — the failing test that names the behavior, request and response records, a stub service, validator, registration, CLI command or endpoint, typed ids and ports with their fakes.
argument-hint: "<Package> <Slice> <behavior> [surface] [command|route] [ids] [ports] [--slice-only]"
allowed-tools: Bash(aw-run *), Bash(node *), Bash(git *), Bash(dotnet *), Read, Grep, Glob, AskUserQuestion
---

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

# /new-slice

Adds one use case to a package that `/new-package` created, exactly as `docs/csharp/scaffolds/new-slice.md`
specifies (that file is the contract; this skill drives its generator, `scripts/scaffold/new-slice.mjs`). The recipe
it encodes: **test (with compiling stubs) → service → endpoint or CLI command → registration.** It leaves exactly one
new red test; everything else stays green.

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## 1. Collect the inputs

Take what the arguments give, then **Ask the user** for every input still missing.

| Input | Flag | Rule |
|---|---|---|
| package | `--package` | an existing `src/<Package>/` declared in `deps.yaml` |
| slice | `--slice` | PascalCase, verb first (`CheckRepo`, `StartItem`); no existing `Features/<Slice>/` |
| behavior | `--behavior` | snake_case sentence for the first test; the test is `<Slice>_<behavior>` |
| surface | `--surface` | `cli`, `http` or `none`, matching the package's host |
| command | `--command` | cli: kebab-case command name (default: the slice in kebab case) |
| route | `--route` | http: `"<METHOD> /path"`; each `{name}` names a typed id (`{itemId}` for `ItemId`; `{id}` when there is one id) |
| ids | `--ids` | new typed ids the request uses, `Name:string\|Guid\|int`, names ending in `Id`; existing ids are reused |
| ports | `--ports` | `Core` port interfaces the service needs; a missing one is created with its fake and contract base. `ports` + `TimeProvider` ≤ 5 |
| slice-only | `--slice-only` | set when other branches scaffold slices into the same package in parallel (Sindri API spec C7, §12) |

## 2. Run the generator

```bash
aw-run -- node scripts/scaffold/new-slice.mjs --package <Pkg> --slice <Slice> --behavior <behavior> --surface <cli|http|none> \
  [--command <cmd> | --route "<METHOD> /path/{fooId}"] [--ids FooId:string] [--ports IFooStore] [--slice-only]
```

Pass `--slice-only` when other branches scaffold slices into the same package in parallel. It writes the slice's
own files and only its lines in `A.cs`, `IdsJsonContext` and `PublicAPI.Unshipped.txt`, then prints the registration,
table and JSON context lines to add by hand in the branch, and the endpoint or command file to write by hand. A shared
edit or new shared file it would need is refused (`NS-SLICE-ONLY`), including a missing `A.cs`, or a missing `IdsJsonContext` when the slice adds an id:
the phase's contract unit adds those. For `Aw.Sindri.Core` and `Aw.Sindri.Features`, the public API file is
`PublicAPI.Unshipped.Engine.txt`, not `PublicAPI.Unshipped.txt`.

The generator's restore, build and test output runs to thousands of lines, so run it through `aw-run --` (`capabilities.md` "Run a command with long output"). The summary keeps the exit code, the last lines and the run folder. Find a refusal or rule id with `aw-run show <run folder> --grep 'NS-|error'` instead of reading the whole log. A host without `aw-run` redirects the output to a file and reads its last 50 lines.

It takes a slot of the heavy-job lock itself, writes the files, records the public API lines (every `RS0016` symbol the
build reports for `Core` and `Features`, Vogen's generated id members included), then runs `dotnet build -warnaserror` and the unit lane (exactly one
failure: the new test) on the package's test project and the architecture tests, and `dotnet format --verify-no-changes` limited to the files it wrote. Any other failure reverts every file it wrote.

Refusals (exit 1, nothing written): `NS-PACKAGE`, `NS-NAME`, `NS-EXISTS`, `NS-BEHAVIOR`, `NS-SURFACE`, `NS-COMMAND`,
`NS-ROUTE`, `NS-IDS`, `NS-PORTS`, `NS-DEPS`, `NS-SLICE-ONLY`. Shared logic is never copied from another slice: if the new slice needs
another slice's code, move it into `Core` first (second use → generalize), then re-run.

## 3. Commit and hand over

Commit the listed files as `test: red <Slice> test (<behavior>)` (with `--slice-only`, also pass on the printed
shared lines), then report the next steps the generator printed:
write the assertion → add the ports to the constructor → implement the service (pure decisions on the domain type in
`Core`) → add the integration test if the slice touches SQL → run the lane through `aw-run -- dotnet test ...`.

## Next steps

- `/specToProvenPR` — take the slice to a proven, review-clean PR
- `/new-slice` — the next use case

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/new-slice-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`new-slice`), `artifacts` (absolute paths: the slice's test, request and response records, stub service and registration edits), `summary` (one line),
plus `package` (package name); `slice` (slice name); `red_test` (the failing test that names the behavior).

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.

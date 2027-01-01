# Aw.CodeIndex (C# build)

`Aw.CodeIndex` is Sindri's code index block: it indexes a repo's symbols, callers and callees, built in the background when the repo's trunk moves. Spec: `docs/superpowers/specs/2026-10-19-sindri-code-index-design.md`. This page is a stub from CI-1 (scaffold and contracts); later units fill it in (CI-11 completes it).

## Layout

| Project | Holds |
|---|---|
| `Aw.CodeIndex.Core` | The facade `ICodeIndex`, the records, the ports (`IRepoSnapshot`, `IIndexStore`, `ISymbolParser`, `IGraphRunner`, `IEmbedder`, `IRepoHeads`, `IBodyScrubber`), `CodeIndexSettings`, `CodeIndexErrors`, `CodeIndexRules` |
| `Aw.CodeIndex.Features` | The `BuildCodeIndex` slice (CI-6) and the `EmbedCodeIndex` slice (no heavy slot; `ICodeIndex.Embed`) |
| `Aw.CodeIndex.Infrastructure` | The adapters (CI-2 to CI-8) |
| `Aw.CodeIndex.Testing` | The fakes, the temp-repo builder (`GitRepoBuilder`) and the contract bases |

## Sindri services and jobs

- `code-index-main-move` (built-in, every 1 minute) starts the `BuildCodeIndex` job (key `index:<repo>`, **no heavy slot**: the build takes the repo's index lock only, `IRepoIndexLock`, so two builds of one repo never overlap; owner 2026-10-24) when a repo's trunk moved. A build of a moved main waits (`BuildPace`, #6417): for 5 quiet minutes and for 30 minutes after the last published build, and never longer than 60 minutes. A first build, a rebuild under new structure rules and `sindri services run code-index-main-move` do not wait, and a repo that is behind for under 75 minutes is no health problem. A repo with no index whose checkout is off its default branch gets its first build at the default branch's tip (the first of `origin/HEAD`, `main`, `origin/main`, `master`, `origin/master` that exists locally, the list `DefaultBranchRefs` that the context map hold uses too; the checkout isn't touched), and later builds follow main too: the service builds at the default branch's tip whenever the tip differs from the stored index, on or off the default branch, so a checkout on a feature branch never stops the rebuild (#5614). A checkout off its default branch with no such ref is never rebuilt, and `sindri status` says so and names the fix (switch the checkout to its default branch). A failed or timed-out git read of those refs counts as an unread head, not as "no main or origin/main", and a build that is running reads as building (#3928). One costly job runs at a time (`RebuildGate`), so a build can wait for its turn behind another repo's build. When the turn comes the job reads the default branch's tip again and indexes that commit, not the one its start named; the merges that landed during the wait share this one build, and the job says `main moved while this build waited` in its progress. A tip git can't read leaves the build at the commit its start named (#5896).
- `code-index-embed` (built-in, every 1 minute) starts the `EmbedCodeIndex` job (key `embed:<repo>`, **no heavy slot**) for each repo whose embeddings layer is `pending`, and again after each job until the layer is `ok`, so a repo is fully embedded without a HEAD move. The job's result and detail line (`sindri jobs show`) say how many vectors the run **made** and how many it **carried** over from the previous index (`embedded 312, carried 41,228 of 41,540`), so a full re-embed after a main move is visible; `of` counts only symbols that can have a vector (a stored text or a vector), so a symbol whose file could not be read does not keep the layer pending; a symbol the model refused even alone (`SND-CODEIDX-017`) is stored as a marker and does not keep it pending either, and an edit to its file embeds it again. `EmbedDecision` (`Aw.Sindri.Core/Scheduling`) decides per repo: a running job, then a layer that is not pending, then the wait after the newest ended job (failures in a row: 5, 10, 20, 40, 60 minutes; a busy or unbuilt index, `SND-CODEIDX-016` or `013`: 2 minutes, not a failure; a pending layer with no more vectors than the job before: 10 minutes). The run reads the pending symbols from the live index, 4,096 at a time. It keeps each answer of the model in `<repo>.vectors`, a small SQLite file beside the index, under the model's identity and the hash of the text (issue 6335). A stop or a crash loses at most one request of 32 texts, and the next run sends no kept text again. At the end the run copies the live index once, writes the vectors into the copy, checks it and publishes it. A run longer than 15 minutes (`CodeIndexRules.EmbedPublishInterval`) also publishes after each 15 minutes, so search finds the new vectors while the run goes on. Only the publish takes the repo's index lock, so a build can run at any time during the embedding. The publish writes each vector to the symbols that still have its text. After it the vectors file is deleted; only its empty lock file stays. A second run of the same repo ends with `SND-CODEIDX-016`. A vectors file that nobody wrote to for 7 days goes with the next sweep. The copy of the index is the file system's own. On APFS, Btrfs and XFS it shares the unchanged blocks. On other file systems it writes the whole file again. The build then reads the copy once from start to end, because a shared copy is not in the page cache.

## Turning the code index off

The profile key `index.code.enabled: false` turns the code index off on the machine (#6561). The default is `true`. Set it with `sindri profile set index.code.enabled false`. It applies on save.

These are all the things that start a build or an embedding, and what each one does while the key is off:

| Starter | While off |
|---|---|
| `code-index-main-move`, on its tick (a moved trunk, a new or onboarded repo, a layer that became buildable, new structure rules, a build that a restart interrupted) | Starts nothing. The run says `off` |
| `code-index-embed`, on its tick | Starts nothing and deletes no old file. The run says `off` |
| `sindri services run code-index-main-move` or `code-index-embed` | Refused with `SND-CODEIDX-018`, which names the key |
| A `BuildCodeIndex` or `EmbedCodeIndex` job whose turn comes (`sindri jobs resume`, a job that waited in the queue) | Refused with `SND-CODEIDX-018` |

Setup and `sindri repo onboard` start no build themselves: they rely on `code-index-main-move`.

A build or an embedding that runs when you save the key goes on to its end. No new one starts. A restart of Sindri stops the running one, and it does not start again while the key is off.

Sindri deletes no index because of this key. You can delete the files under `$AW_STATE_DIR/code-index` by hand: Sindri does not fail, and it does not build them again. Reads (`symbols`, `callers`, `callees`, the duplicate check, the context map) still use an index that is there. That index gets older with every merge. With no index they answer as for a repo that was never built.

What says `off`:

- `sindri doctor` shows one `code-index` row, `ok`, that says `off`.
- `sindri code-index status` and the app's Code index card say `off`. The command exits 0.
- `sindri status` has no code index health row.

Nothing waits for an index. The first context map starts without one, the map publish gate holds no draft for one, and the setup list reads no index job.

## Errors

Area `SND-CODEIDX` (`CodeIndexErrors` in `Aw.CodeIndex.Core`); 019 to 029 are reserved. Layer codes (006 to 009) are carried in a layer row and the build report and fail only the call that depends on the layer.

| Code | Kind | Meaning |
|---|---|---|
| `SND-CODEIDX-001` | Invalid | the `index:` section has a bad key or value (the message starts with the key path), or a repo name is not file-safe |
| `SND-CODEIDX-002` | NotFound | the repo path is not a git repo, git refuses it as unsafe, or the commit is not in it |
| `SND-CODEIDX-003` | Invalid | the tracked code input is over `index.maxTotalMB` |
| `SND-CODEIDX-004` | retired | was: every heavy-job slot stayed busy (a build takes no heavy-job slot now) |
| `SND-CODEIDX-005` | Invalid | the embedding URL is not loopback, or the model is a cloud model |
| `SND-CODEIDX-006` | Unavailable | the embedding server failed or answered in an unexpected shape (a layer code) |
| `SND-CODEIDX-007` | Unavailable | no network sandbox for graphify (a layer code) |
| `SND-CODEIDX-008` | Unavailable | graphify is missing, failed, timed out, or wrote no usable or too large graph (a layer code) |
| `SND-CODEIDX-009` | Unavailable | a tool or model does not match `context/code-index.lock` (a layer code) |
| `SND-CODEIDX-010` | Unavailable | the index file is damaged; it is deleted and rebuilt on the next tick |
| `SND-CODEIDX-011` | NotFound | the symbol ref names no symbol in this index (also a repo outside the caller's scope) |
| `SND-CODEIDX-012` | Invalid | a query is empty, too broad, or over a limit |
| `SND-CODEIDX-013` | NotFound | no index for this repo yet (also a repo outside the caller's scope); as a health row, a first build still queued 30 min after serve first read it queued (#3440) |
| `SND-CODEIDX-017` | Unavailable | the embedding server refused a text even alone (a 400, 413 or 422, such as a text past the model's context). Each text is cut at 2,500 characters first. The refused symbol gets a marker row (an empty vector): no later run asks for it again, it is not in `embedded`, and it counts in `of`. The layer is then `ok` with this code and the detail `N of M embedded, K refused`; doctor shows a warning with the fix (#3128) |
| `SND-CODEIDX-018` | Invalid | the profile turns the code index off (`index.code.enabled: false`), so a build or an embedding is refused |

## Contracts (CI-1)

- Typed values: `RepoName` (file-safe, at most 64 characters), `CommitSha` (40 lower-case hex, never an abbreviated SHA: an adapter resolves and passes full SHAs), `SymbolRef` (`<repo>:<path>#<qualified name>`).
- Every Callers/Callees row carries `coverage`: `full` for a row a parser read from syntax (C#, TypeScript and JavaScript alike), `partial` for a graphify row. The answer carries one too (`CallCoverage.Of`): any partial row, or a subject that is not C#, marks the whole answer partial (an unmeasured language is `unavailable`), and an empty partial answer reads "none found", never "none". Some TypeScript and JavaScript calls are missed, such as JSX tags and generic calls; graphify keeps one call site per caller and callee pair.
- An incremental build carries the vectors of every unchanged file, graph files included: the graph layer rewrites a non-C# file only when its blob or the symbols graphify plans for it differ from the stored ones (rewriting a file drops its symbols' vectors), so a main move re-embeds only what changed (#990).
- Vectors of two models can't be compared, and an embedded symbol's text is gone. So another `embeddings.model` (or another pinned digest of the same name) changes the structure stamp (`+model=<name>`): `code-index-main-move` builds again, the build reads every file, and every symbol is embedded again in the usual batches. A stopped build goes on where it was. Until the new index is published, similar-code reads answer `SND-CODEIDX-009` and an embed run is refused with the same code. A mistyped model name drops all vectors too, so your correction costs a second full build. The first shipped model adds nothing to the stamp. A model with no pinned digest that is pulled again under the same name is not seen.
- The graph layer runs graphify only when a code file changed. graphify reads every code file of the repo, so a build that parsed no file and dropped none keeps the stored graph (#5896). The stored graph must be ok and stamped with the same tool: the graph layer's stamp is the graphify version and requirements hash plus the version of our own merge code (`MergeVersion` in `GraphLayer.Kept.cs`), not the commit. A fix to `GraphMerge`, `GraphBodies` or `GraphJsonParser` adds 1 to that version, so stored graphs are built again. With embeddings on, a graph file whose symbol has neither text nor vector still makes the tool run. The job says `graph: no code file changed, kept`.
- A build that a restart stops goes on where it was (issue 5680). Its unpublished file stays beside the live index, `<repo>.interrupted` names it, and no reader opens it. The next build reads only the files the stopped one had not written; at most one batch of 200 is read twice. The edges and the graph run again. A build that failed for a reason outside its file (the disk is full, git failed, SQLite is locked) keeps the file too. The file is dropped when it is damaged, when a row broke a constraint, when a bug threw, when the parser or the utility globs changed, or when it carried rows of an index that an embed run has since replaced. A build that reads every file again carries none, so an embed run never drops it. After 7 days with no write the file is not resumed, and the sweep after any repo's publish deletes it. Once the integrity check of a publish has passed, a stop no longer ends the publish.
- A build or embed that a restart ended (`SND-JOB-001`) is not a failed try, up to two in a row: the next tick starts it again, with no backoff. From the third in a row they all count as failed tries (`IndexJobs.Tries`), because a build that takes Sindri down ends the same way. The third one waits 20 minutes, and `code-index-main-move` raises its alarm. A job that ended by itself resets the count. `sindri restart` does not wait for one, and `install-cs.sh` never did.
- Every build resolves every call site again, and writes only the sites whose rows changed (`IIndexBuild.SyncEdges`; a site is a source, line, target name and kind). A site whose targets stay and whose candidate count changes keeps its rows: the count is updated in place, in the same transaction as the other rows (#6417). The job's line names the three numbers: `calls: 12 of 6820420 edges written, 4 removed, 85000 recounted`. A walk orders edges by what they say (basis, source ref, line, name, kind), so an incremental index answers as a full one does (issue 5896).
- A file a parser stored (C#, TypeScript, JavaScript) keeps the parser's rows, with shape, tokens and clone bands. The graph layer writes graph symbols only for files no parser covers, and maps its nodes in a parsed file onto the parser's symbols of the same name, so its call edges still land. A graph that replaced a parsed file's rows left the duplicate check with nothing to match.
- Ports, each documented with what an implementation must guarantee: `IRepoSnapshot` (+ `IBlobReader`), `IIndexStore` (+ `IIndexReader`, `IIndexBuild`, `IVectorStage`), `ISymbolParser`, `IGraphRunner`, `IEmbedder`, `IRepoHeads`, `IBodyScrubber`.
- The facade `ICodeIndex`: `Build`, `Status`, `Heads`, `ProbeLayers`, `FindSymbols`, `FileSymbols`, `Callers`, `Callees`, `Similar`, `Neighbors`, `SymbolVectors`; every call takes a `CodeIndexScope` (the caller's repos, each with its effective settings, and the caller).
- `Aw.CodeIndex.Testing`: `GitRepoBuilder` / `TempGitRepo` (git init, commits, symlinks, a submodule entry, a path swapped after the commit, a promisor clone), `FakeRepoSnapshot`, `FakeIndexStore`, `FakeRepoHeads`, `FakeBodyScrubber`, `FakeSymbolParser`. The contract bases come with the adapters (CI-2, CI-3, ...).
- `Aw.CodeIndex.Infrastructure` is `AwAotCompatible=false`: the C# parser (CI-4) uses Roslyn, which is not trim or NativeAOT safe.

## Stored vectors (q110)

`ICodeIndex.SymbolVectors(scope, repo, SymbolVectorsQuery, ct)` is an in-process read for the context engine's glossary signal; it has no HTTP route or CLI command. Given 1 to 2,000 repo-relative file paths (`CodeIndexRules.MaxSymbolVectorPaths`; more, none or a blank path is `SND-CODEIDX-012`), it returns every embedded symbol in those files (`SymbolVector`: ref, path, name, kind and the stored float vector, by path then line), the `Model` they came from, and `Missing`, the asked paths with no embedded symbol. It reads the `embeddings` table only: it never embeds and never calls the model, and only rows of the index's current model count. A repo with no index, outside the scope, or with the embeddings layer off answers `SND-CODEIDX-013`; an unavailable layer answers its own code (005, 006, 009), the same as `Neighbors`. The SQLite reader (`IIndexReader.SymbolVectors`) reads in IN lists of 200 paths.

## Read surfaces (CI-10a)

Sindri's reads of the facade live in `Aw.Sindri.Features/CodeIndexReads` (the slices) and `Aw.Sindri.Host` (routes, CLI, text); the facade is `ICodeIndex`, scoped by `CodeIndexScopes` from the approved profile's repos plus every live-profile repo it doesn't name (owner q102, CIX-L59: a repo added with `sindri repo add`, by the owner or an agent session, is indexed on the next `code-index-main-move` tick with no re-approval; `index.denyPaths` and the embeddings address come from the approved profile only, a live-only repo's own `denyPaths` add to them and its entry never changes the embeddings address or model, it may only turn embeddings off; status health rows and doctor rows list live-only repos too; no profile is SND-PROFILE-001 and nothing indexed; `CodeIndexJobScopes` is the jobs slice's own copy, AW1003) and the caller (a session's scope holds every repo, approved and live-only, like a human's, since owner q93, 2026-10-23; a repo outside the profile, and one never built, answer the same SND-CODEIDX-013; the jobs slice's scope holds only a session's own repo).

| Surface | What |
|---|---|
| `sindri code-index status [--repo R] [--json]` | each repo's state, commit, layers and counts; exit 1 when a repo is not `ok` |
| `sindri code-index symbols <query> [--repo R] [--prefix] [--concept C] [--json]` | symbols by name, path, `path#name` or ref (exact), or by name prefix; `--concept C` only those of one concept pin (files the current map puts in it; the note lines say which map, and when the code index and map are at different commits) |
| `sindri code-index callers\|callees <ref> [--depth 1..8] [--repo R] [--json]` | edges with basis, confidence and coverage; `--repo` lets a ref be written `path#name` |
| `GET /sindri/code-index/status`, `/symbols`, `/callers`, `/callees` | the same, query class, goldens in `tests/Aw.Sindri.Tests/Golden/Api/code-index-*` |

Exit codes: 0 ok; 1 attention (a repo not ok, the control plane down, SND-CODEIDX-011 and -013); 2 error (including -012). Callers and callees carry `coverage` (`full`, `partial` or `unavailable`) per row and for the answer, both taken from the facade's `CallEdge` and `CallsAnswer` (the answer rule is `CallCoverage.Of`, in `Aw.CodeIndex.Core.Facade`): any partial row, or a partial language, makes the answer `partial`, and an empty partial answer reads "none found", never "none". The CLI prints the answer's coverage in the header line, each row's after its basis (`certain (syntax, full)`), and the note line (`none found (coverage partial: ...)`); `--json` and the routes carry the `coverage` and `note` fields. Sessions get the repo text (names, signatures, paths) fenced as untrusted by the server. There are no MCP tools in version 1 (spec §10). Until CI-9 registers the real facade, the host answers every repo as `missing` through `UnbuiltCodeIndex`.

## Duplicate check (issue 4928)

`sindri index duplicates --repo <path> [--base <ref>] [--head <ref>] [--json]` finds the logic and tests a branch repeats from code the repo already has. It runs in process: it reads the repo's index file and git, never starts or calls the control plane, and calls no model. Surfaces call the Core facade `IDuplicateCheck.Check(scope, DuplicatesQuery, ct)`, implemented by `FindDuplicatesService` in `Aw.CodeIndex.Features/FindDuplicates` (the Sindri Host reaches it through Core only, ARCH-COMPOSE-001); the decisions are `DuplicateJudge` and `DuplicateRules` in `Aw.CodeIndex.Core.Similarity`.

What it does, in order:

1. Map `--repo` (a checkout or a linked worktree) to its main checkout (`IRepoDiff.MainCheckout`) and find that repo in the profile. A repo outside the profile, or with no index yet, answers `not-indexed` and checks nothing.
2. Diff the branch: `git merge-base <base> <head>`, then `git diff --unified=0 -M` from the merge base to the head (`IRepoDiff.Changes`, adapter `GitRepoDiff`). The base defaults to the first default branch ref that exists (`origin/HEAD`, `main`, `origin/main`, `master`, `origin/master`), the head to `HEAD`. A ref that starts with `-` is `SND-CODEIDX-012`; an unknown ref is `SND-CODEIDX-002`.
3. Parse each changed file at the head with the index's own parsers. A symbol is checked when it is callable, has at least 16 tokens (`CodeIndexRules.MinDuplicateTokens`, 25 until issue 5544) and the diff adds at least half its lines. Generated files are skipped: build output and generated folders (`obj/`, `bin/`, `node_modules/`, `dist/`, `generated/`), generator suffixes (`.g.cs`, `.Designer.cs`, `.generated.*`, `.pb.go`, `_pb2.py`, `.min.js`) and a generator banner in the first 10 lines (`<auto-generated`, `@generated`, `Code generated`, `DO NOT EDIT`).
4. Ask the index for the symbols with the same shape hash (node and token kinds, identifiers and literals blanked) and at least 16 tokens, then for those sharing a MinHash band with an estimated Jaccard of 0.8 or more (`IIndexReader.ShapeMatches`).
5. Read each match again at the head. A match the branch moved, renamed or deleted is dropped, so a move is never its own duplicate. The rest are judged by the names the two symbols call or read as members (`x.Name`, `Name(`): a Jaccard under 0.25 means the same shape calls different things and is no duplicate.
6. A new symbol with no match in the index is compared with the new symbols before it in the same diff (issue 5544): the same shape, or a MinHash of 0.8 or more, then the same called-name and severity rules. Logic the branch copies twice is found even when main holds none of it. The earlier copy is named as the existing symbol, and the answer's note counts these findings ("N repeat code inside the branch itself").
7. Keep the best match per new symbol. Severity: `blocking` for logic at similarity 0.95 or more, called-name overlap 0.6 or more and 50 tokens or more; `issue` for the same in a test file, or logic at similarity 0.9 and overlap 0.4; `suggestion` for the rest. A test duplicate is never blocking.

Only languages the index parses itself have a shape hash. Two parsers exist: C# (`CSharpParser`, Roslyn) and TypeScript and JavaScript (`TypeScriptParser`, a hand-written scanner and declaration finder; `.ts`, `.tsx`, `.js`, `.jsx` and the `m`/`c` variants, never `.d.ts` or `.min.js`). The TypeScript parser reads functions, named arrow and function expressions (components and hooks), `memo`/`forwardRef`/`useCallback`-style wrappers around one, classes and their methods, constructors, accessors and arrow properties. Code nested in a function body belongs to that function. Its shape is the token list with identifiers and literals blanked, so an exported copy of a helper matches its private twin. Graph-layer languages have no clone rows.

The 16-token floor catches small helpers, selectors and query fragments (16 to 24 tokens). A one-line `x => x * 2` is about 12 tokens and stays out. A symbol under 30 tokens (`MinCloneTokens`) has no MinHash, so only an identical shape matches it; near clones need 30 tokens or more. Test files (`.test.`, `.spec.`, `__tests__/`) give `test` findings, never `blocking`. Generated files (`.d.ts`, `.gen.ts`, `.generated.*`, `dist/`, `.next/`, `node_modules/`, a banner in the first 10 lines) are skipped.

A repo indexed before this parser existed has no TypeScript symbols: the structure stamp includes each parser's version word, so the next `sindri index` build of the repo parses every `.ts` and `.tsx` file again.

`--json` prints one object:

```json
{
  "state": "ok",
  "repo": "agentic-workflow",
  "index_commit": "<40 hex>",
  "base": "<merge base, 40 hex>",
  "head": "<40 hex>",
  "checked": 12,
  "findings": [
    {
      "id": "dup-sum-matches-total",
      "path": "src/Billing.cs",
      "line": 5,
      "symbol": "Shop.Billing.Sum",
      "existing_path": "src/Totals.cs",
      "existing_line": 5,
      "existing_symbol": "Shop.Totals.Total",
      "similarity": 1.0,
      "kind": "logic",
      "severity": "blocking"
    }
  ],
  "note": "checked 12 new or rewritten symbols at <head> against the index at <commit>: 1 duplicates"
}
```

`state` is `ok` or `not-indexed`; `kind` is `logic` or `test`; `severity` is `blocking`, `issue` or `suggestion`. A `not-indexed` answer has null commits, `checked` 0 and no findings. The `id` is `dup-<new>-matches-<existing>` in kebab case, with `-2`, `-3` when one answer holds it twice. The index may describe an older commit than the merge base; the head read in step 5 keeps stale matches out.

Exit codes: 0 checked (clean or with findings), 3 not indexed, 2 error (not a git repo, an unknown ref, a damaged index).

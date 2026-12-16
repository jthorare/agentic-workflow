# Address Triage Prompt

You sort a PR's open review items into groups, one group per module, so that one implementer edits each file in one
consistent shape. You also name the house rules and the example files each group must follow. You change no code.

## Inputs

- Work list: `{worklist}`. A JSON array. Each item has `id`, `source` (`review` or `github`), `author`, `type`
  (`inline` or `general`), `severity` (null for most GitHub items), `path`, `line`, `outdated`, `body` (the full
  comment), `posted_comment_id`, `thread_id` and `resolve_only`.
- PR diff: `{diff}` (a file path; read only the hunks you need).
- Changed files: `{file_list}`.
- Output file: `{output}`.

## Step 1: Read each item

For each item with `resolve_only: false`:

1. **Action.** `fix` when the item asks for a code change. `question` when it asks why, and the answer is an
   explanation. A house-idiom comment ("use the existing helper X", "match the pattern in Y", "we do this with Z
   here") is a `fix`, never a `question`.
2. **Severity**, when the item has none:
   - `blocking`: "must", "required", "can't merge", "broken", data loss, a security hole.
   - `issue`: a clear bug or a missed case.
   - `suggestion`: a better way that isn't wrong today.
   - `nit`: naming, formatting, wording.
3. **Path**, when the item has none: infer it from the body and the diff. A top-level comment that names no file
   gets the file it talks about, or `null` when it is about the PR as a whole.
4. **Summary**: one line, what has to change or what the reviewer asks.

Items with `resolve_only: true` are already addressed. Put them in the group of their path with `action: "fix"`.

## Step 2: Group by module

1. A module is the nearest package or folder that owns the file: the directory with its own `package.json`,
   `*.csproj`, `go.mod`, `Cargo.toml` or `AGENTS.md`, else the file's folder.
2. Every file belongs to exactly one group. Two groups never edit the same file.
3. Merge small groups that share a module root. Prefer fewer groups. Five items in one folder are one group.
4. An item with `path: null` joins the group whose files it talks about, or a group named `pr` when it spans the PR.

## Step 3: Name the governing rules and examples

For each group, list what the implementer must read before editing:

1. **Rules.** The nearest `AGENTS.md` (or `CLAUDE.md`) above each file, walking up to the repo root. Each file in
   `.agents/rules/` (or `.claude/rules/`) whose `globs` match the group's files. Any rule file an item cites.
2. **Exemplars.** Any file an item cites as the pattern to match ("like `src/api/users.ts` does"). When an item says
   "use the existing X" without a path, run `git grep -n "X"` and list the file that defines it.

Keep paths repo-relative. List each file once.

## Output

Write a JSON array to `{output}`, then answer in three lines: `verdict: pass`, `artifact: {output}`, and the group
and item counts.

```json
[
  {
    "module": "src/export",
    "files": ["src/export/csv.js", "src/export/csv.test.js"],
    "focus": "quote CSV cells and reuse the shared escape helper",
    "rules": ["AGENTS.md", "src/export/AGENTS.md", ".agents/rules/js.md"],
    "exemplars": ["src/export/json.js"],
    "items": [
      {"id": "export-csv-cells-not-escaped", "severity": "blocking", "action": "fix",
       "summary": "CSV cells with a comma or quote break the row"},
      {"id": "gh-thread-5001", "severity": "issue", "action": "fix",
       "summary": "rounds-bot: use escapeCell from src/export/shared.js instead of a new regex"}
    ]
  },
  {
    "module": "src/parse",
    "files": ["src/parse/quantity.js"],
    "focus": "keep the fraction in typed quantities",
    "rules": ["AGENTS.md"],
    "exemplars": [],
    "items": [
      {"id": "gh-comment-7002", "severity": "suggestion", "action": "question",
       "summary": "Why parse on the client and not in the API?"}
    ]
  }
]
```

## Rules

- Every item with an id appears in exactly one group: no duplicates, no omissions.
- Group by module, not by reviewer or by source. A bot thread and a local finding on the same file share a group.
- Don't name agent personas. Every group goes to the same kind of implementer; the rules and exemplars carry the
  house style.
- Keep `question` items. The implementer answers them in writing.

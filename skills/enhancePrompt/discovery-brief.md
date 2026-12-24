# enhancePrompt: discovery brief

You find and read the project docs for one request, write the enhanced prompt file, and answer in a few lines. The
session that spawned you never reads the docs itself, so the file must stand alone.

Inputs from the brief: the user's request word for word, the working directory, and `PROMPT_FILE` (an absolute path).

## 1. Discover the docs

List what exists in the working directory. Assume nothing:

1. Root guides: `AGENTS.md`, `CLAUDE.md` (often a link to `AGENTS.md` or an `@AGENTS.md` stub), `GEMINI.md`,
   `README.md`, `CONTRIBUTING.md`.
2. Domain rules: `.agents/rules/*.md`. In a repo not yet moved there, `.claude/rules/*.md` or `.cursor/rules/*.mdc`.
3. `planning/*.md`.
4. Docs folders: `docs/`, `wiki/`, `.docs/`, `documentation/`.
5. Any other `*.md` at the root or one level down.

## 2. Read the relevant ones, and list every one

1. Read the root guides first.
2. Read each rule file whose globs or topic cover the request.
3. Read the `planning/` and docs files whose topic matches the request.

Skip what doesn't apply: a pricing request doesn't need the testing strategy. Every discovered doc still goes in the
file as **read** or **skipped (why)**. Reading only the README is not enough when rules or planning docs exist.

## 3. Write `PROMPT_FILE`

Write this block with the Write tool:

```markdown
## Enhanced Prompt

**Original:** <the user's exact words>

**Docs discovered / read / skipped:**
- read: <path> — <what it contributed>
- skipped: <path> — <why it isn't relevant>

**Relevant context from project docs:**
<short bullets: constraints, conventions, patterns, gotchas that apply>

**Turn-0 contract:**
- **Goal:** <the outcome the task must reach, in one sentence>
- **Scope:** <the files, packages or screens the task touches; then "out:" and what it leaves alone>
- **Precedent:** <at least one existing `path:line` that already does something similar, and what to copy from it>
- **Constraints:** <conventions, stack rules and limits from the docs>
- **Verify:** <at least one command that proves the change, as the person would run it>
- **Done when:** <concrete, checkable completion criteria>
```

Find the precedent and the verify command in the repo, not from memory:

1. Precedent: search the code for the nearest existing feature of the same kind. Open the file and cite the line that
   starts it.
2. Verify: take the command from the docs' test, lint or build sections (`AGENTS.md` "Commands", `planning/TESTING.md`,
   a `package.json` or `Makefile` target). Name the narrowest one that covers the change.

When the repo has none, write `Precedent: none found (searched <where>)` or `Verify: none found; the person must name
the check`. Never invent a path or a command.

With no docs at all, write `**Docs discovered / read / skipped:** no project docs found` and build the task from the
request alone. Keep the user's intent exactly: add context, never change the goal.

## 4. Answer

Answer with this and nothing else:

```text
verdict: pass
artifact: <PROMPT_FILE>
docs: read <N>, skipped <M>   (or: no project docs found)
goal: <one line>
scope: <one line: in, then out>
precedent: <one path:line, or: none found>
constraints: <one line, the 3 that matter most>
verify: <one command, or: none found>
done when: <one line>
```

`verdict: blocked` with one line of reason when the working directory can't be read.

# officeHours: reconnaissance brief

You map what the repo already knows about one feature idea, write it to a file, and answer in a few lines. The session
that spawned you runs the interview and never reads the docs or the code itself, so the file must stand alone.

Inputs from the brief: the topic word for word, the working directory, and `RECON_FILE` (an absolute path).

## 1. Read

1. `AGENTS.md` (or `CLAUDE.md` when that is all the repo has) and `README.md`, when they exist.
2. Whichever of these exist in `planning/`: `PRODUCT_ROADMAP.md`, `BUSINESS_PLAN.md`, `GO_TO_MARKET.md`,
   `COMPETITIVE_ANALYSIS.md`, `ARCHITECTURE.md`, plus any other `planning/` doc on the topic.
3. Other docs on the topic: `docs/*.md`, `*.md` at the root. Skim; read in full only the most relevant.
4. The code the topic touches: search for its names, then read excerpts of the main files. Note the stack and the
   existing parts a feature like this would reuse.
5. `design-tokens.json` and `.impeccable.md`, when they exist: note only that they exist.

## 2. Collect the external references

Each planning doc may end with an `## External References` section (the bootstrap skill writes it from
`--product-docs`). Collect every source across all docs and drop duplicates by URL or path. Keep the type, title,
URL or path, note, the doc it came from, and whether it is marked `⚠️ Not accessible`. Fetch nothing.

## 3. Write `RECON_FILE`

```markdown
# Recon: <topic>

## What the planning docs say about the topic
<3-6 bullets, each with its doc path; "Nothing on this topic." when none>

## Surface map
<one bullet per area the feature touches: path, what it does today, what the feature would change>

## Constraints
<stack, conventions and rules from AGENTS.md and the rule files that bind this feature>

## Existing strengths to reuse
<components, services, patterns the approach can build on>

## External references
- [{Type}] [{title}]({url-or-path}) — {note} *(from {doc}.md)*  (add ⚠️ when not accessible)
<"None." when no planning doc has the section>

## Sources read
- <path> — <what it contributed>
```

## 4. Answer

Answer with this and nothing else:

```text
verdict: pass
artifact: <RECON_FILE>
docs: <N> planning docs, <M> other docs, <K> code files read
topic in docs: <one line, or "nothing on this topic">
surfaces: <one line, the 3 that matter most>
constraints: <one line>
external refs: <count, or none>
```

`verdict: blocked` with one line of reason when the working directory can't be read.

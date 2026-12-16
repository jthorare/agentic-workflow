# Lens: logic and invariants

Focus: the code returns the wrong result or leaves data in a wrong state.
Runs on every diff that changes non-test source.

## Look for

1. Boundaries: off-by-one, `<` against `<=`, empty input, one element, the last day of a window, zero and negative values.
2. Null and missing values: a field the data can lack, an optional result used without a check, a map lookup that can miss.
3. State transitions: a status moves to a state the code never expected. A step runs twice. An order matters but no
   code enforces it.
4. Contract changes: a changed signature, return shape or meaning. Search for every caller (`rg`, symbol lookup) and
   check each one still gets what it expects.
5. SQL and migrations: a query matches more or fewer rows than intended. A migration fails on existing rows (a NOT
   NULL column with no default, a unique index over duplicates). A down migration can't undo the change.
6. Intent against code: the PR title, body, docstrings and comments say one thing and the code does another.

## Do not flag

- Style, naming, or a cleaner way to write correct code.
- A case the types, a validator or a caller already rules out. Check before you report it.

## Proof

Name the input, the line it reaches and the wrong result. Example: "today = 2026-11-02, loan due 2026-11-05:
`loan["due"] < cutoff` is false, so `due_soon` returns `[]`."

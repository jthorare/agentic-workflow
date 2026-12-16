# Lens: duplication and simplification

Focus: the diff adds logic the repo already has, or code nothing needs.
Runs when the diff adds non-trivial source or helper logic.

## Look for

1. Repo-wide duplicates. Take each new function, class or helper. Search the repo for one that does the same job.
   Search for its key calls, its constants and similar names (`rg`, symbol lookup). The diff alone never shows this.
   Report a match with its `file:line` and say which one to keep.
2. Copies inside the diff: the same block pasted twice with one value changed.
3. Dead branches: a condition that can never be true, a parameter every caller passes the same value, code after a
   `return`.
4. Speculative code: an option, hook or abstraction with one caller and no plan for a second.

## Do not flag

- Two similar functions with different rules behind them. Read both before you call them duplicates.
- Taste: a shorter way to write the same thing. Report only what removes a real duplicate or dead code.

## Proof

Name both places as `file:line` and the input on which they behave the same. Severity: `issue` when the copies already
disagree on a case, `suggestion` when they agree today.

# Repository Hygiene & Slop Rubric (shared)

Single-source polyglot rubric for eliminating AI-generated slop, dead abstractions, and hygiene regressions. Referenced by both `skills/deslop/SKILL.md` and `skills/review/SKILL.md` (`repo-standards`, `duplication-and-simplification`, and `reviewer` lenses). Contains zero private-repo rules.

## Core Hygiene Principles

1. **Delete before abstracting.** Unused helpers, dead feature flags, commented-out blocks, and orphaned files are liabilities — remove them instead of keeping them "just in case".
2. **No silent swallowing.** Empty `catch` blocks, ignored errors, and fallback defaults that mask corrupt state or failed I/O are bugs.
3. **One source of truth.** Never copy-paste validation, formatting, parsing, or constants across sibling modules; call or extract the shared module.
4. **No defensive clutter.** Drop redundant null/type checks that the language's type system or caller contract already guarantees, and drop narrating comments that restate the next line of code.
5. **No speculative wrappers.** A helper or class with a single caller that only forwards arguments without enforcing an invariant adds indirection without value.
6. **Keep diffs scoped.** Never mix unrelated formatting sweeps, drive-by renames, or opportunistic refactors into a focused change.

## Polyglot Slop Checklist

### TypeScript / JavaScript
- Unnecessary `as any`, `as unknown as T`, `@ts-ignore`, or `@ts-expect-error` without an explanation.
- Redundant optional chaining (`?.`) or nullish coalescing (`??`) on non-nullable typed values.
- Unused imports, dead props, empty `catch {}` blocks, stray `console.log` debug statements, or unawaited promises.
- Wrapper components or hooks that only forward props/arguments with no added state or invariant.

### C# / .NET
- Swallowed exceptions (`catch { }`, `catch (Exception) { return null; }`) or `Task.Run` / `.Result` / `.GetAwaiter().GetResult()` sync-over-async in async paths.
- Suppressing nullable warnings (`!`) without a checked precondition, or adding `#pragma warning disable` without a ticket/reason.
- Duplicate DTO/record types for an existing contract, or unused `using` directives and unreferenced private helpers.
- Hand-rolled string/JSON/path parsing where standard library or shared kernel helpers already exist.

### Python
- Bare `except:` or `except Exception: pass` swallowing failures silently.
- Mutable default arguments (`def f(items=[])`), unused imports, or dead compatibility shims.
- Redundant `isinstance` / `is not None` checks inside code paths already narrowed or typed.
- Duplicated utility functions across modules instead of importing the shared helper.

### Go
- Ignored error returns (`_ = fn()` without documented justification) or wrapping errors without `%w` context.
- Unused exported symbols, premature single-implementation interfaces, or stuttering names (`user.UserService`).
- Goroutines launched without cancellation (`context.Context`) or bounded wait/cleanup.

### Shell (Bash / POSIX `sh`)
- Missing `set -euo pipefail` (or explicit error handling) in standalone scripts, unquoted variable expansions (`$var` instead of `"$var"`).
- Non-portable GNU-only flags (`sed -i` without suffix, `readlink -f`, bash 4+ associative arrays in bash 3.2 scripts).
- Uncleaned temp files (missing `trap ... EXIT`) or dead commented-out command blocks.

## Severity Guide

| Pattern | Severity in `/review` | Action in `/deslop` |
|---|---|---|
| Swallowed error / silent fallback masking failure | `blocking` | Fix and add or run test |
| Copy-pasted helper repeating an existing shared module | `blocking` (`gate: "sprawl"`) | Replace with call to existing helper |
| Dead code, stray debug logs, unused imports, narrating comments | `issue` / `suggestion` | Remove cleanly |
| Speculative single-caller wrapper or redundant defensive checks | `suggestion` | Inline when behavior-preserving |

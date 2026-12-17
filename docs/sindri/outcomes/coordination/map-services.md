# Detect conflicting project plans before work starts

Source snapshot `46b9eed53d`. The anchors below exist today. Changes and test targets are proposed.

| Current entry | Proposed runtime responsibility |
|---|---|
| `src/Sindri/Aw.Sindri.Features/GetProject/GetProjectService.cs:20` · `Handle` | Resolve the project and its approved revision. Feed the comparison with normalized repo, symbol, schema and API identities. |
| `src/Sindri/Aw.Sindri.Features/ProjectFacts/ContextProjectFacts.cs:25` · `Read` | Read related owners and active work in one bounded batch. Distinguish incomplete context from an empty match. |
| `src/Sindri/Aw.Sindri.Features/Boards/BoardPrSweepService.cs:36` · `Run` | Use the existing scheduled sweep pattern for reconciliation. Keep PR closure detection separate. Do not infer project completion from a closed PR. |

## Callers and effects

Compare #5222 sibling audit results across projects on intake, plan change and merge. Index write targets by stable repository and semantic identity. Retrieve candidates sharing a target, then compare operations and compatibility windows. A shared path alone is advisory. A destructive migration with an active old reader requires a sequencing decision.

Order the pair by project ID. Include both plan revisions and the target in the decision key. Send one question to the owning card and reference it from the other. Reread both plans before applying an answer. A stale answer cannot unblock work. If context is missing, report unknown and retry the read.

Use the records from PR 1. Recheck their version at commit and discard a superseded result. Return one result on the existing card. Use the #4912 inbox for a decision only when a person can act. PR 3 owns rendering. No second queue or automatic external writes.

## Disable

Stop comparing new plans, retain prior decisions and remove stale automatic holds after a fresh read.

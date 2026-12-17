# Track where guidance came from and when to retire it

Source snapshot `46b9eed53d`. The anchors below exist today. Changes and test targets are proposed.

| Current entry | Proposed runtime responsibility |
|---|---|
| `src/Sindri/Aw.Sindri.Host/Evolution/EvolutionService.cs:50` · `Scan` | Read bounded, opted-in source windows. Exclude machine-generated instructions and retain only private references and scrubbed summaries. |
| `src/Sindri/Aw.Sindri.Infrastructure/Evolve/SqliteProposalStore.Save.cs:75` · `Merge` | Merge independent confirmations by normalized behavior and owner. Preserve rejection history and prevent retries from inflating support. |
| `src/Sindri/Aw.Sindri.Features/GetProposal/GetProposalService.cs:12` · `Handle` | Return the evidence references, affected callers, competing guidance, revision and recommended disposition to the existing proposal detail. |

## Callers and effects

Extend the #5222 learning registry and retirement flow from positions 9–12. Distinguish a report from a confirmed correction. One root event echoed by multiple harnesses is a single observation. When a source changes, invalidate affected recommendations and recompute applicability before reuse. Keep provenance private even after publication.

Prefer deleting conflicting guidance when a deterministic check covers it. Replay a failing fixture and valid counterexample on every supported provider before promoting or removing a rule. A missing evaluation stays pending. Only a reviewed change alters active behavior. Rejection suppresses equivalent proposals without burying genuinely new evidence.

Use the records from PR 1. Recheck their version at commit and discard a superseded result. Return one result on the existing card. Use the #4912 inbox for a decision only when a person can act. PR 3 owns rendering. No second queue or automatic external writes.

## Disable

Pause nominations and restore the prior reviewed guidance while retaining rejection and retirement history.

# Verify behavior after a release reaches its intended users

Source snapshot `46b9eed53d`. The anchors below exist today. Changes and test targets are proposed.

| Current entry | Proposed runtime responsibility |
|---|---|
| `src/Sindri/Aw.Sindri.Infrastructure/Workflow/GraphHttpClient.cs:39` · `Send` | Reuse network restrictions. Add a dedicated read-only adapter that accepts only preconfigured probe IDs and GET routes. Reject arbitrary URLs, credential headers and redirects. |
| `src/Sindri/Aw.Sindri.Infrastructure/Workflow/GraphHttpHandler.cs:24` · `MayConnect` | Preserve connection-time address checks. Refuse a host that resolves outside its approved boundary. |
| `src/Sindri/Aw.Sindri.Core/Graph/Blocks/AskOwnerBlock.cs:88` · `CheckAnswer` | Offer one incident decision for a confirmed breach. Check actor and target revision before recording an answer. No command may deploy or revert. |

## Callers and effects

Consume the release and cohort mapping from #5222 positions 16–17. Resolve merged changes through the verified release manifest. Pin configuration, minimum sample, threshold, comparison window and accountable owner before the first observation. Use existing aggregate telemetry. Never collect response bodies or user identifiers into shared evidence.

A scheduled activity reads one bounded window per release and requirement. Dedupe by build, environment, cohort, window and probe revision. Missing samples remain pending until the deadline, then become unknown. A breach cites the observed value, denominator, expected bound and rollback instructions. Stop on supersession. A healthy deployment alone cannot close the card.

Use the records from PR 1. Recheck their version at commit and discard a superseded result. Return one result on the existing card. Use the #4912 inbox for a decision only when a person can act. PR 3 owns rendering. No second queue or automatic external writes.

## Disable

Pause scheduled probes, preserve previous observations and mark unobserved outcomes unknown.

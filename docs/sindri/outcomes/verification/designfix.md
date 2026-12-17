## One decision on the existing item

Mount **proof receipts** in ItemSheet until Boards (#4912) supplies the host. Move the same projection then. Keep only the current decision at the top. Use **Needs you** for the inbox and **Needs decision** for an actionable question. Link to Workflows for run history.

Reuse the same SheetDetail entries in ItemSheet and the inbox. Put requirement, tested revision, compared values and mutation result in Card.PrimaryDetails. Put supporting evidence in Card.MoreDetails. Keep history collapsed.

Replay the fixture first. Check the issue link and the approved scope digest before showing proof as current. Missing or changed scope leaves the result unknown. Needs you only opens the authenticated owner interaction. Viewing evidence or following a link never changes an outcome. Require an explicit authorized decision.

### Question identity and order

Add an optional card ID to NeedsYouRow for legacy compatibility. For a bound question use `<card id>:<kind>:<decision id>:<revision>` with escaped components. The revision identifies the decision inputs, never a poll. Upsert by that ID. Supersede an older revision atomically and reject its replies.

Use one proposed mapping for all six features. Add these NeedsYouKind values only for human choices. Sort by existing Urgency then age. The highest ranked active decision leads the card. Keep remaining items reachable in the full inbox when Home truncates.

| Choice | Proposed kind | Urgency |
|---|---|---|
| Confirmed production regression | DeploymentBreach | Pulse |
| Conflicting plans | ClaimConflict | Colour |
| Disputed proof | ProofDecision | Colour |
| Validated preview | WorkflowPreview | Colour |
| Rule change | GuidanceChange | Calm |
| Measurement tradeoff | MetricDecision | Calm |

### States and actions

| State | Card and inbox |
|---|---|
| Loading | Show “Loading proof receipts…” and retain the last checked time if known. Disable decisions. |
| Offline | Offer Retry. Keep cached evidence dated. Never invent a first timestamp. |
| Current | Show the result. If no choice is due, show “No decisions” in the inbox. |

Use **unknown** for missing evidence and **failed** for a measured miss. Keep the reason beside the requirement.

- Unknown — “The evidence could not be read. Retry the check.”
- Stale — “The head changed. Recheck the new revision.”
- Timeout — “The check timed out. No result was recorded.”
- Failed — “Guard removal went undetected.”

Set AutomationProperties.Name on the detail group and every action. Announce a new question once per row ID. Restore focus after closing details.

### Independent design review

Claude design findings in source order — 1 host, 2 shared details, 3 priority, 4 identity, 5 loading, 6 accessibility, 7 labels, 8–9 proof states, 10 navigation.

## One decision on the existing item

Mount **rollout evidence** in ItemSheet until Boards (#4912) supplies the host. Move the same projection then. Keep only the current decision at the top. Use **Needs you** for the inbox and **Needs decision** for an actionable question. Link to Workflows for run history.

Reuse the same SheetDetail entries in ItemSheet and the inbox. Put artifact, cohort, window and observed sample count in Card.PrimaryDetails. Put supporting evidence in Card.MoreDetails. Keep history collapsed.

Replay the fixture first. Read-only throughout. Investigate opens evidence without deploying, rolling back or filing an incident. Needs you only opens the authenticated owner interaction. Viewing evidence or following a link never changes an outcome. Require an explicit authorized decision.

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
| Loading | Show “Loading rollout evidence…” and retain the last checked time if known. Disable decisions. |
| Offline | Offer Retry. Keep cached evidence dated. Never invent a first timestamp. |
| Current | Show the result. If no choice is due, show “No decisions” in the inbox. |

Only PR 2 creates a question. One confirmed breach opens **Investigate**. Further observations of that breach update the same row. Reopening the same breach reuses its decision ID. PR 3 only links to it. “Waiting for you” means a person can act.

- Partial rollout — “Only part of the target cohort has this release.”
- Missing attribution — “These observations cannot be linked to the release.”
- Stale signal — “Telemetry stopped before the window closed.”
- Insufficient traffic — “No traffic yet” at zero, or “8 of 30 qualifying edits observed” with a partial sample.

Traffic remains pending inside the window and becomes unknown at the deadline if insufficient. None of these causes implies success.

Set AutomationProperties.Name on the detail group and every action. Announce a new question once per row ID. Restore focus after closing details.

### Independent design review

Claude design findings in source order — 1 host, 2 identity, 3 priority, 4 single question, 5–6 cause labels, 7 loading, 8 accessibility, 9 navigation.

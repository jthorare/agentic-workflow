## One decision on the existing item

Mount **workflow preview** in ItemSheet until Boards (#4912) supplies the host. Move the same projection then. Keep only the current decision at the top. Use **Needs you** for the inbox and **Needs decision** for an actionable question. Link to Workflows for run history.

Reuse the same SheetDetail entries in ItemSheet and the inbox. Put typed connections, allowed effects and missing grants in Card.PrimaryDetails. Put supporting evidence in Card.MoreDetails. Keep history collapsed.

Replay the fixture first. Preview only until explicitly granted. No draft preview authorizes execution or publication. Needs you only opens the authenticated owner interaction. Viewing evidence or following a link never changes an outcome. Require an explicit authorized decision.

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
| Loading | Show “Loading workflow preview…” and retain the last checked time if known. Disable decisions. |
| Offline | Offer Retry. Keep cached evidence dated. Never invent a first timestamp. |
| Current | Show the result. If no choice is due, show “No decisions” in the inbox. |

Keep the full graph in Workflows. At the consuming node link back to the card for the sole explanation. Beside the disabled activation request show “diagnose.report supplies text. verify.report requires DiagnosticReport v1.” Provide a link to the offending binding.

After a scope, catalog or compiler change show “This preview is out of date. Validate the new plan and review it again.” Disable activation until validation and fresh approval succeed.

Set AutomationProperties.Name on the detail group and every action. Announce a new question once per row ID. Restore focus after closing details.

### Independent design review

Claude design findings in source order — 1 host, 2 shared details, 3 identity, 4 priority, 5 mismatch, 6 message location, 7 stale copy, 8 accessibility, 9 navigation.

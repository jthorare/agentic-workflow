## One decision on the existing item

Mount **rule evidence** in ItemSheet until Boards (#4912) supplies the host. Move the same projection then. Keep only the current decision at the top. Use **Needs you** for the inbox and **Needs decision** for an actionable question. Link to Workflows for run history.

Reuse the same SheetDetail entries in ItemSheet and the inbox. Put guidance revision, replacement and remaining references in Card.PrimaryDetails. Put supporting evidence in Card.MoreDetails. Keep history collapsed.

Replay the fixture first. Retain the current rule until all four providers pass both fixtures. A draft never activates a rule. Needs you only opens the authenticated owner interaction. Viewing evidence or following a link never changes an outcome. Require an explicit authorized decision.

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
| Loading | Show “Loading rule evidence…” and retain the last checked time if known. Disable decisions. |
| Offline | Offer Retry. Keep cached evidence dated. Never invent a first timestamp. |
| Current | Show the result. If no choice is due, show “No decisions” in the inbox. |

Use only **candidate**, **approved**, **contested** and **retired** for rule state. Keep these search outcomes distinct.

- Completed — “0 found in 4 searched sources.” Show the actual source count. Empty results alone never justify removal.
- Incomplete — “Search did not finish.” Disable the draft choice until every source and provider check is complete.

Beside **Retain** show “Keeps the rule. Nothing is deleted.” Beside **Request draft** show “Creates a draft. Nothing is deleted.” Bind the draft to this revision.

Set AutomationProperties.Name on the detail group and every action. Announce a new question once per row ID. Restore focus after closing details.

### Independent design review

Claude design findings in source order — 1 search states, 2 host, 3 action copy, 4 rule vocabulary, 5 loading, 6 accessibility, 7 navigation.

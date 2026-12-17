## One decision on the existing item

Mount **sibling claims** in ItemSheet until Boards (#4912) supplies the host. Move the same projection then. Keep only the current decision at the top. Use **Needs you** for the inbox and **Needs decision** for an actionable question. Link to Workflows for run history.

Reuse the same SheetDetail entries in ItemSheet and the inbox. Put shared owner, both planned writes and proposed order in Card.PrimaryDetails. Put supporting evidence in Card.MoreDetails. Keep history collapsed.

Replay the fixture first. Keep comparisons advisory until verified. Reserve Blocked for proven incompatible writes under an enabled policy. Needs you only opens the authenticated owner interaction. Viewing evidence or following a link never changes an outcome. Require an explicit authorized decision.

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
| Loading | Show “Loading sibling claims…” and retain the last checked time if known. Disable decisions. |
| Offline | Offer Retry. Keep cached evidence dated. Never invent a first timestamp. |
| Current | Show the result. If no choice is due, show “No decisions” in the inbox. |

Use **Possible overlap** for an unproven collision and **Blocked** for verified incompatible writes under an enabled policy. Ignore read-only pairs. Keep any block on refresh failure and show “Last checked <time>, refresh failed.” Without access show “Another project may affect this change. Ask its owner for access.” Hide all restricted names and links.

The pair key replaces the decision ID. Sort the immutable project IDs with their revisions and shared target. Pin one owner card when first recorded. The sibling links to that question. Offer **Wait** (default), **Order writes** and **Revise scope**. No timeout approves work.

Set AutomationProperties.Name on the detail group and every action. Announce a new question once per row ID. Restore focus after closing details.

### Independent design review

Claude design findings in source order — 1 host, 2 shared details, 3 pair identity, 4 priority, 5 refresh, 6 access, 7 severity, 8 choices, 9 loading, 10 accessibility, 11 navigation.

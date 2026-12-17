# Production feedback

**Did the fix reach the affected users?** A merge and a successful deployment cannot show which users received a fix. Low traffic can make a broken path appear healthy.

On the work card, choose **Inspect rollout evidence**. In the example, the release is in production. Only 8 of the required 30 edits ran in the affected cohort. The result remains unknown.

![Proposed Production feedback card](mockups/first.png)

## Pilot

The repository owner acts as release owner and pins cohort, guardrail and window. Replay one local OpenTelemetry fixture with lost_write events and qualifying edit IDs. Live use requires a separately approved read-only source. Require 30 distinct edits over 24 hours. At expiry surface one decision. After 48 hours without a decision leave it unknown and suppress repeat prompts. No automatic incident routing, flag change or feedback export.

Reuse #5222 release receipts. Later opt-in work may route sanitized incidents to investigation, open a prevention proposal and propose retiring a flag. Each needs a separate decision.

## Proposed pull requests

- [ ] [Record what actually deployed and what followed](prs/pr-01.md)
- [ ] [Verify behavior after a release reaches its intended users](prs/pr-02.md)
- [ ] [Trace a merged PR to its deployment outcome](prs/pr-03.md)

## Acceptance

- [ ] Pin a success predicate, guardrails, cohort, minimum sample, time window and owner before release. In this example require 30 distinct qualified edits across a full 24 hours and zero lost fields. Any confirmed loss overrides the sample floor.
- [ ] Run the failure and recovery cases in the PR plans. Include the inputs, expected result and observed result.
- [ ] Demonstrate the card at desktop and compact widths, including unavailable data, stale evidence and keyboard navigation.
- [ ] Run the performance and bug sweeps. Record a decision for each exception before rollout.
- [ ] Measure **Premature closure** using Closures without qualified observations / closures. Proposed target **0%**. Collect four weeks of baseline before drawing conclusions.

## Design packet

[Requirements and tests](doc.md) · [Engineering](engineering.md) · [Integration](developer.md) · [Pilot instructions](adoption.md) · [Interaction details](designfix.md) · [Review history](reviews/ledger.json)

Open the downloaded packet locally for the [interactive card](mockups/card.html), [product design](product-design.html), [technical design](tdd.html) and [slides](deck.html).

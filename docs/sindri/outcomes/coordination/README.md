# Cross-project coordination

**Who else is changing this behavior?** Independent projects can change the same API without ever editing the same line. Conflicts surface after implementation.

On the work card, choose **Compare both plans**. In the example, two projects change the version field. One deletes it while the other still sends it.

![Proposed Cross-project coordination card](mockups/first.png)

## Pilot

A project lead independently enumerates every unordered pair of active approved plans sharing a contract during baseline. Include missed matches. Pilot suggestions only. Require at least 20 independently identified overlapping pairs and fewer than 10% late surprises. Any missed breaking write disables blocking. Enable enforcement only with verification PR 2 evidence and explicit owner acceptance. No sample means no expansion.

Consumes #5247 card identity and #5253 grouping. Start with two synthetic projects. Use verification receipts before releasing a blocked consumer.

## Proposed pull requests

- [ ] [Record cross-project claims on shared behavior](prs/pr-01.md)
- [ ] [Detect conflicting project plans before work starts](prs/pr-02.md)
- [ ] [Resolve a conflicting sibling claim](prs/pr-03.md)

## Acceptance

- [ ] Compare active claims in both directions. Read and read coexist. A breaking write against a live reader requires ordering or a shared owner. A similar name alone creates a suggestion.
- [ ] Run the failure and recovery cases in the PR plans. Include the inputs, expected result and observed result.
- [ ] Demonstrate the card at desktop and compact widths, including unavailable data, stale evidence and keyboard navigation.
- [ ] Run the performance and bug sweeps. Record a decision for each exception before rollout.
- [ ] Measure **Late dependency surprises** using Late confirmed conflicts / overlapping pairs. Proposed target **Under 10%**. Collect four weeks of baseline before drawing conclusions.

## Design packet

[Requirements and tests](doc.md) · [Engineering](engineering.md) · [Integration](developer.md) · [Pilot instructions](adoption.md) · [Interaction details](designfix.md) · [Review history](reviews/ledger.json)

Open the downloaded packet locally for the [interactive card](mockups/card.html), [product design](product-design.html), [technical design](tdd.html) and [slides](deck.html).

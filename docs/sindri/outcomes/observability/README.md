# Workflow observability

**Which step keeps pulling you back in?** Token totals and run counts hide retries and unfinished work. An automation can look cheaper simply by abandoning hard cases.

On the work card, choose **Inspect questions and retries**. In the example, ten bugs entered the sample. Eight reached verified completion, two remain open. Four retries belong to those same bugs.

![Proposed Workflow observability card](mockups/first.png)

## Pilot

The primary unit is one admitted bug. Count all questions raised including unanswered ones. Record PR measures separately. Derive outcomes from the ledger. The repository owner adjudicates ambiguous cases. Keep unresolved labels visible. Pilot one card with decisions and retries. Defer a latency explorer. Suppress recommendations until response coverage and throughput hold steady.

Instrument alongside #4912 and #5222 from the first pilot. Reuse their case IDs. Distinguish verification, human acceptance and production outcomes.

## Proposed pull requests

- [ ] [Define denominators and missing data for outcome metrics](prs/pr-01.md)
- [ ] [Count eligible outcomes and explain missing measurements](prs/pr-02.md)
- [ ] [Trace owner decisions and retries to the original case](prs/pr-03.md)

## Acceptance

- [ ] Define the cohort at intake. Use stable work identity for denominators, preserve censored work and charge retries to their original item. Compare identical risk classes and provider versions. Never rank people.
- [ ] Run the failure and recovery cases in the PR plans. Include the inputs, expected result and observed result.
- [ ] Demonstrate the card at desktop and compact widths, including unavailable data, stale evidence and keyboard navigation.
- [ ] Run the performance and bug sweeps. Record a decision for each exception before rollout.
- [ ] Measure **Human questions per bug** using Distinct actionable questions raised / eligible bugs. Proposed target **At most 1**. Collect four weeks of baseline before drawing conclusions.

## Design packet

[Requirements and tests](doc.md) · [Engineering](engineering.md) · [Integration](developer.md) · [Pilot instructions](adoption.md) · [Interaction details](designfix.md) · [Review history](reviews/ledger.json)

Open the downloaded packet locally for the [interactive card](mockups/card.html), [product design](product-design.html), [technical design](tdd.html) and [slides](deck.html).

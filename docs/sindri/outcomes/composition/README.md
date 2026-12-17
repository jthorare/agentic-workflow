# Workflow composition

**What will Sindri do if I approve?** Owners have to remember which skills to run and which outputs each accepts. A plausible plan can also ask for permissions the task never needed.

On the work card, choose **Inspect execution plan**. In the example, a request to fix a lost edit produces a diagnosis, a conditional fix, verification and review. No production writes are proposed.

![Proposed Workflow composition card](mockups/first.png)

## Pilot

Start with compile and preview of one bug-fix block. Disable execution, child calls and publishing. Record plan.routing_corrected on an owner edit to the selected route, keyed by intent and version. Replay prior rejections and reruns from baseline. A rerun alone proves no routing error. Before runtime require correction savings, no drop in valid completions and tested #5248, #5251, #5252 and #4964 contracts. Store plan consent as a signed ledger decision distinct from push permission.

Consumes #5248 bindings, #5251 decisions and #5252 continuation. Reuse the existing bug-fix-orchestrator as one block. Show its internal phases as explanations. #4964 owns push permission.

## Proposed pull requests

- [ ] [Compile typed plans into existing workflow graphs](prs/pr-01.md)
- [ ] [Check contracts when workflows call each other](prs/pr-02.md)
- [ ] [Preview a typed workflow before activation](prs/pr-03.md)

## Acceptance

- [ ] Allow the model to propose known blocks and edges. Compile them against pinned types, branch outcomes, permissions, bounds and budget. Render the preview from the compiled plan. Reject unknowns before launch.
- [ ] Run the failure and recovery cases in the PR plans. Include the inputs, expected result and observed result.
- [ ] Demonstrate the card at desktop and compact widths, including unavailable data, stale evidence and keyboard navigation.
- [ ] Run the performance and bug sweeps. Record a decision for each exception before rollout.
- [ ] Measure **Manual workflow selection** using Manual routing corrections / submitted intents. Proposed target **Under 15%**. Collect four weeks of baseline before drawing conclusions.

## Design packet

[Requirements and tests](doc.md) · [Engineering](engineering.md) · [Integration](developer.md) · [Pilot instructions](adoption.md) · [Interaction details](designfix.md) · [Review history](reviews/ledger.json)

Open the downloaded packet locally for the [interactive card](mockups/card.html), [product design](product-design.html), [technical design](tdd.html) and [slides](deck.html).

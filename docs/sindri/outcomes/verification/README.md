# Verification engine

**Which promise still lacks proof?** A green suite can miss the behavior the customer reported. A reviewer has to reconstruct what the tests actually exercised.

On the work card, choose **Inspect failed proof**. In the example, both tabs saved. Only the second edit survived. Three of four checks passed on commit b72.

![Proposed Verification engine card](mockups/first.png)

## Pilot

PR 1 pins the required comparisons. PR 2 first replays fixtures. This extends the review gate with per-caller assertion identity and comparable inputs. Feed the existing gate. Observe at least 30 applicable requirements and require zero false passes with no drop in verified coverage before enabling isolated mutation. Keep mutation disabled if inconclusive.

Extends the proof contract in #5222. Keep its readiness decision as the sole authority. Start with fixture replay while the contract stabilizes.

## Proposed pull requests

- [ ] [Bind each verification result to one requirement](prs/pr-01.md)
- [ ] [Verify each requirement against the tested change](prs/pr-02.md)
- [ ] [Show the inputs that changed the result](prs/pr-03.md)

## Acceptance

- [ ] Derive required checks from impact and approved scope before executing. Compare outputs from old and new callers on identical seeds. Mutate the relevant guard in an isolated copy. A surviving required mutant, flaky fixture or untested caller leaves the requirement open.
- [ ] Run the failure and recovery cases in the PR plans. Include the inputs, expected result and observed result.
- [ ] Demonstrate the card at desktop and compact widths, including unavailable data, stale evidence and keyboard navigation.
- [ ] Run the performance and bug sweeps. Record a decision for each exception before rollout.
- [ ] Measure **Requirements reaching review without valid proof** using Missing proof / applicable requirements. Proposed target **0%**. Collect four weeks of baseline before drawing conclusions.

## Design packet

[Requirements and tests](doc.md) · [Engineering](engineering.md) · [Integration](developer.md) · [Pilot instructions](adoption.md) · [Interaction details](designfix.md) · [Review history](reviews/ledger.json)

Open the downloaded packet locally for the [interactive card](mockups/card.html), [product design](product-design.html), [technical design](tdd.html) and [slides](deck.html).

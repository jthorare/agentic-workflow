# Engineering knowledge maintenance

**Can we delete this instruction?** A fix often leaves another paragraph for every agent to remember. Some paragraphs duplicate executable checks and eventually disagree with them.

On the work card, choose **Compare removal evidence**. In the example, three separate corrections describe one stale save. An executable concurrency test now catches it. Two reminders may be redundant.

![Proposed Engineering knowledge maintenance card](mockups/first.png)

## Pilot

Start with a manually selected inventory and count duplicate active rules before nomination. If none exist, stop. Show one private deletion after one provider replay. Require all four providers before adoption. Extend provenance and contradiction search only after the audit. Require removal of at least a quarter of the original duplicates with no increase in repeated defects or total instructions.

Build on #5222 learning and retirement. Add provenance and contradiction handling to its proposal queue. Reuse the existing skill proposer.

## Proposed pull requests

- [ ] [Track the source and retirement of shared knowledge](prs/pr-01.md)
- [ ] [Track where guidance came from and when to retire it](prs/pr-02.md)
- [ ] [Review a proposed deletion with evidence](prs/pr-03.md)

## Acceptance

- [ ] Map a confirmed correction to one invariant and a canonical owner. Prefer deletion, reuse, types, lint or a behavioral test before a prompt. Only retain judgment that an executable rule cannot express.
- [ ] Run the failure and recovery cases in the PR plans. Include the inputs, expected result and observed result.
- [ ] Demonstrate the card at desktop and compact widths, including unavailable data, stale evidence and keyboard navigation.
- [ ] Run the performance and bug sweeps. Record a decision for each exception before rollout.
- [ ] Measure **Retired duplicates** using Removed baseline duplicates / original duplicates. Proposed target **At least 25%**. Collect four weeks of baseline before drawing conclusions.

## Design packet

[Requirements and tests](doc.md) · [Engineering](engineering.md) · [Integration](developer.md) · [Pilot instructions](adoption.md) · [Interaction details](designfix.md) · [Review history](reviews/ledger.json)

Open the downloaded packet locally for the [interactive card](mockups/card.html), [product design](product-design.html), [technical design](tdd.html) and [slides](deck.html).

# Design review

Autoplan checked product scope, architecture, design, developer experience and security. The [ledger](ledger.json) records 10 findings and their resolutions across 2 rounds. The [last consolidated review](r2/consolidated-review.md) records the final decision.

An independent Claude Opus session reviewed the same six designs across those five areas. Recommendations overlap with the ledger. They are grouped by the contract they changed.

- [Pilot and scope](../README.md) and [adoption](../adoption.md) include the intake cohort, baseline and expansion criteria. Abandoned work stays visible.
- [Architecture and security](../engineering.md) define authority, version checks, restart behavior and dependencies.
- [Developer integration](../developer.md) distinguishes existing code from proposed paths and identifies the PR responsible for each change.
- [App behavior](../designfix.md) defines the interim detail screen, stale states, keyboard behavior and evidence. See the [browser checks](../shots/review.md).

These reviews cover the design. Implementation, production validation and rollout approval remain open.

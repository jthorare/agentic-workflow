# Lens: product experience

Focus: what a person using the product sees when this change ships.
Runs when UI, routes, templates or user-visible flows change.

## Look for

1. Unhappy states: loading, empty, error, slow network, no permission. Each changed screen shows something sensible in
   each.
2. Accessibility that linters miss. Where does focus go after a dialog closes? Does it work with only a keyboard?
   What does a screen reader read out? Is colour the only signal?
3. Evidence: the newest `pack.json` (or the desktop pack for a desktop UI) covers every changed route, component or
   flow. The reviewer prompt's "Evidence" section says when a gap is `blocking`.
4. Intent: the PR title, body or linked ticket promises a behaviour. Check the change delivers it, and nothing a user
   relies on changed by accident.

## Do not flag

- Visual taste with no mockup or design rule behind it.
- A state the product can't reach. Check the route or the data first.

## Proof

Name the screen or route, the state, and what the user sees. Example: "`/loans` with zero loans renders an empty table
with no message and no way to add one."

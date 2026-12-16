# Lens: architecture

Focus: the change bends a boundary other code relies on.
Runs only when the diff adds a package or module, adds a cross-boundary import, or changes a DB or RPC schema.

## Look for

1. Dependency direction: a lower layer that now imports a higher one, or a cycle between packages.
2. New packages and modules: the name, the place in the tree and the public surface match how the repo splits code.
3. Schemas: a DB, RPC, event or API shape change that breaks old readers, old writers or stored data. Check the
   rollout order (readers first, then writers).
4. A shared contract changed in one place: every producer and consumer of the schema moves together.

## Do not flag

- A preference for another pattern when the repo has no rule and the change breaks nothing.

## Proof

Name the import or schema change and the code it breaks. Example: "`orders.proto` renames `total` to `amount`; the
mobile client still reads `total`, so old app versions show 0."

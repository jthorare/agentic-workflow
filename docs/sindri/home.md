# Home

Home is the list of things that wait on you. This page covers how Home orders it. The full design is `docs/superpowers/specs/2026-11-12-sindri-home-inbox-design.md`.

## How ranking works

Home ranks at read. Each call to `GET /sindri/home` rebuilds the order from the rows and the links between them, so the order is never stale.

A row sorts by four keys, in this order:

1. **Blocks**, high first. Blocks counts the open objects that cannot move until you act on this row's object. The count follows the links (`item-of`, `closes`, `stacked`, `merge-order`) up to 3 hops. An object reached by two paths counts once, and the row's own object never counts. Merged, closed and done objects do not count. A snoozed object does.
2. **Weight**, high first. Each row reason has a weight from 0 to 9. The defaults: asking, question, decision 6; review requested, new commits, ready to merge 5; mention, DM, failed, limited, recycle 4; assigned, due 3; system 2.
3. **Since**, old first. The row that has waited longest wins a tie.
4. **Id**, in ordinal order. This only settles an exact tie.

The list shows blocks above 99 as 99, and a row's peek names up to 20 of its dependents.

### Example

A DM from Sam (since 09:02) and a review request on PR #3120 (since 07:30) both block nothing. Both have blocks 0, so weight decides: the review has weight 5 and the DM has 4. The review sits first.

Set `home.rank.weights.dm: 9` and the DM sits first, because 9 beats 5 on the second key. Blocks still beat weight: a row with more blocks stays above both, whatever the weights say.

### Change a weight

Edit `profile.yaml`, or run `sindri profile set home.rank.weights.dm 9`. The change is live at once. A value above 9 or below 0, or a reason Home does not know, is refused with the key path. The key table is in [profile.md](profile.md).

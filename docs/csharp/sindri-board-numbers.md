# The numbers of a board

`sindri board numbers <board> [--since 7d|<date>|<time>] [--public] [--json]` counts one board over a period, from the
ledger's first event on. It serves the weekly comment of the teams ([protocol](../teams/protocol.md), section 7).
The route is `GET /sindri/boards/{board}/numbers?since=&public=1`. It reads only. The default period is 7 days.

| Number | Rule |
|---|---|
| Cards | Cards of the board that something happened to in the period: added, moved, a step ran, a wait reached into the period, or a rescue. With none, the command prints `no cards` |
| Finished | A card that entered the finished column (`Done`, else the last one) in the period, with a merged pull request. A merge record is a `board.pr` event, or the merge event that started a run |
| Rescued by hand | A card with one of the actions below by a person. Each card counts once |
| Continued by itself | Runs that Sindri continued (`workflow.run.continued`, `by: sindri`). `not measured` until that event exists |
| Waits for a person | How long a question was open: count, median and longest. A question that still waits counts up to now |
| Waits for a launch slot | How long a step said `launch slot` |
| Steps run again | A step of a workflow that ran for the same card before. Runs that continued after a restart count apart |

The rescues:

- a run started again: `wf rerun`, or `wf run` for a workflow that already ran for the card
- a run continued with `by: person`
- a cancelled run
- a card moved back to an earlier column, or reopened
- hands-off turned on
- a step taken over

A person is one at the computer (`human:`) or on a paired device (`remote:dev_`). An agent session is not a person, and
neither is the Mate (`human:mate`), so the command ignores their actions. An answer to a question is no rescue.

The end of a running run doesn't say who cancelled it. So a person's cancel command takes the run that ended closest
to it, within 2 minutes. A command given before that run had ended counts as the same request. So two
different runs that are cancelled before the first one ends count once.

A merge known only from the stored GitHub record isn't counted, because the ledger has no event for it.

Not measured: commits by hand on a card's branch and waits for the views. No event records them.

`--public` prints numbers only: no board name, card title or workflow name, also with `--json`.

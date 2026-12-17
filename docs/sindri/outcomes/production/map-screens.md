# Trace a merged PR to its deployment outcome

## Existing surfaces

At origin/main `46b9eed53d`, run `git ls-tree -r --name-only 46b9eed53d src/Sindri/Aw.Sindri.Ui/Views`. Count the .axaml files by folder, including sheets and styles. Reviews has 5, NeedsYou has 6 and Boards has 0. Use the Boards integration (#4912) for the card host. Do not add a second board.

Inspect the following files with `git show 46b9eed53d:<path> | nl -ba`.

| Entry | Source | Existing behavior |
|---|---|---|
| Selected card | `src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:14–18` | PrimaryPr, HandsOff and Version identify the binding and automation state. |
| Reviews | `src/Sindri/Aw.Sindri.Ui/Views/Reviews/ReviewPageView.axaml:71–101` | Strip, Panels and Checks supply the visible detail. |
| Owner question | `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:11–19` | ForWorkflowQuestion constructs a row. |
| Inbox | `src/Sindri/Aw.Sindri.Host/Endpoints/GetNeedsYouEndpoint.cs:10` | GET /sindri/needs-you reads the inbox. |
| Decision controls | `src/Sindri/Aw.Sindri.Ui/Views/NeedsYou/NeedsYouPage.axaml:122–152` | Card details and actions share the current selection. |

## Proposed interaction

Return to the same card after merge to inspect the deployed revision and measured outcome. Show environment, cohort, deployed artifact, source revision, observation window and expected versus observed behavior. Link the authorized deployment record and the relevant check.

A successful build reaches a test environment. The production row still waits until the matching production artifact appears. A merge alone means awaiting deployment. A missing signal after the observation window means unknown. A confirmed regression remains visible after rollback.

Ask an owner to investigate a confirmed regression. Never deploy or roll back from the evidence panel. Keep the same card ID through navigation. Restore keyboard focus on return. Use text labels for status. Do not rely on color.

## Reference image

`shots/current.png` is a byte-identical copy of `46b9eed53d:docs/superpowers/specs/2026-11-04-sindri-pr-review-page-design/mockups/screens/review-a-page-merged-1440.png`. This archived design fixture illustrates the existing interaction. It predates this proposal. It does not demonstrate the proposed behavior.

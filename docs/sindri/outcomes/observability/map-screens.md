# Trace a slow operation to the expensive step

## Existing surfaces

At origin/main `46b9eed53d`, run `git ls-tree -r --name-only 46b9eed53d src/Sindri/Aw.Sindri.Ui/Views`. Count the .axaml files by folder, including sheets and styles. Shell has 7, NeedsYou has 6 and Boards has 0. Use the Boards integration (#4912) for the card host. Do not add a second board.

Inspect the following files with `git show 46b9eed53d:<path> | nl -ba`.

| Entry | Source | Existing behavior |
|---|---|---|
| Selected card | `src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:14–18` | PrimaryPr, HandsOff and Version identify the binding and automation state. |
| Shell | `src/Sindri/Aw.Sindri.Ui/Views/Shell/HealthPage.axaml:113–179` | ProblemLines, StateBoxLines and Detail.Process supply the visible detail. |
| Owner question | `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:11–19` | ForWorkflowQuestion constructs a row. |
| Inbox | `src/Sindri/Aw.Sindri.Host/Endpoints/GetNeedsYouEndpoint.cs:10` | GET /sindri/needs-you reads the inbox. |
| Decision controls | `src/Sindri/Aw.Sindri.Ui/Views/NeedsYou/NeedsYouPage.axaml:122–152` | Card details and actions share the current selection. |

## Proposed interaction

Display eligible, measured, missing and excluded counts for a frozen cohort. Expand the slowest run for timing and token usage. Show queue time and retries where recorded. Display the operation, duration, baseline window and budget. Expand the slowest steps to see queue time, execution time and retries for a scrubbed trace.

A run takes 12 seconds, including 9 seconds waiting for a worker. Open the timing breakdown before blaming the query. Mark missing samples as unavailable. Compare equivalent workloads and show the aggregation window. Keep measurements separate from suspected causes.

Ask for an owner decision only when a measured breach requires a tradeoff. Collapse repeated samples into the existing question. Keep the same card ID through navigation. Restore keyboard focus on return. Use text labels for status. Do not rely on color.

## Reference image

`shots/current.png` is a byte-identical copy of `46b9eed53d:docs/evidence/feat-sindri-ui-u0/health.png`. This archived app capture shows the Health page. It predates this proposal. It does not demonstrate the proposed behavior.

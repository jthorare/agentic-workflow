# Show the inputs that changed the result

## Existing surfaces

At origin/main `46b9eed53d`, run `git ls-tree -r --name-only 46b9eed53d src/Sindri/Aw.Sindri.Ui/Views`. Count the .axaml files by folder, including sheets and styles. Reviews has 5, NeedsYou has 6 and Boards has 0. Use the Boards integration (#4912) for the card host. Do not add a second board.

Inspect the following files with `git show 46b9eed53d:<path> | nl -ba`.

| Entry | Source | Existing behavior |
|---|---|---|
| Selected card | `src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:14–18` | PrimaryPr, HandsOff and Version identify the binding and automation state. |
| Reviews | `src/Sindri/Aw.Sindri.Ui/Views/Reviews/ReviewPageView.axaml:87–135` | Panels, Checks and Lines supply the visible detail. |
| Owner question | `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:11–19` | ForWorkflowQuestion constructs a row. |
| Inbox | `src/Sindri/Aw.Sindri.Host/Endpoints/GetNeedsYouEndpoint.cs:10` | GET /sindri/needs-you reads the inbox. |
| Decision controls | `src/Sindri/Aw.Sindri.Ui/Views/NeedsYou/NeedsYouPage.axaml:122–152` | Card details and actions share the current selection. |

## Proposed interaction

Group proof by approved requirement and tested revision. Display the reference, input seed and first mismatched output. Distinguish a surviving mutation from a failed runner. Open the differential proof panel to compare the two revisions. A separate row shows the changed condition and the test that detected it.

A boundary input produces 7 on the reference and 8 on the candidate. Open the minimized input and reproduce that difference. A surviving mutation means no test detected the change. Show the missing assertion separately from a behavioral mismatch. Missing baseline data means unverified.

Ask whether a documented behavior change is intentional. An answer cannot erase a surviving mutation. Keep the same card ID through navigation. Restore keyboard focus on return. Use text labels for status. Do not rely on color.

## Reference image

`shots/current.png` is a byte-identical copy of `46b9eed53d:docs/superpowers/specs/2026-11-04-sindri-pr-review-page-design/mockups/screens/review-a-1000.png`. This archived design fixture illustrates the existing interaction. It predates this proposal. It does not demonstrate the proposed behavior.

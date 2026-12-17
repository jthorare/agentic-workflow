# Review a proposed deletion with evidence

## Existing surfaces

At origin/main `46b9eed53d`, run `git ls-tree -r --name-only 46b9eed53d src/Sindri/Aw.Sindri.Ui/Views`. Count the .axaml files by folder, including sheets and styles. NeedsYou has 6 and Boards has 0. Use the Boards integration (#4912) for the card host. Do not add a second board.

Inspect the following files with `git show 46b9eed53d:<path> | nl -ba`.

| Entry | Source | Existing behavior |
|---|---|---|
| Selected card | `src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:14–18` | PrimaryPr, HandsOff and Version identify the binding and automation state. |
| NeedsYou | `src/Sindri/Aw.Sindri.Ui/Views/NeedsYou/NeedsYouPage.axaml:122–152` | Card.PrimaryDetails, Card.MoreDetails and Card.Controls supply the visible detail. |
| Owner question | `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:11–19` | ForWorkflowQuestion constructs a row. |
| Inbox | `src/Sindri/Aw.Sindri.Host/Endpoints/GetNeedsYouEndpoint.cs:10` | GET /sindri/needs-you reads the inbox. |
| Decision controls | `src/Sindri/Aw.Sindri.Ui/Views/NeedsYou/NeedsYouPage.axaml:122–152` | Card details and actions share the current selection. |

## Proposed interaction

Show the guidance revision, supporting corrections, changed contract, replacement and remaining consumers. Link sanitized counterexamples and record any missing evidence. Open the candidate from the existing card. Display its source revision, replacement if present, remaining references, search coverage and links to sanitized evidence.

A rule appears unused until an adapter loads it by name. Open the reference and retain the rule. An unreadable source or surviving reference blocks the proposal. Zero search results alone cannot justify removal. Keep prior content available for comparison.

Offer retain or request a deletion draft. Neither choice deletes content. Bind any draft to the inspected revision. Keep the same card ID through navigation. Restore keyboard focus on return. Use text labels for status. Do not rely on color.

## Reference image

`shots/current.png` is a byte-identical copy of `46b9eed53d:docs/superpowers/specs/2026-10-20-sindri-ui-f3-redesign/screens/needs-you-900.png`. This archived design fixture illustrates the existing interaction. It predates this proposal. It does not demonstrate the proposed behavior.

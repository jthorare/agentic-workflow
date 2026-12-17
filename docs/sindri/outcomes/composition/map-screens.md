# Preview a typed workflow before activation

## Existing surfaces

At origin/main `46b9eed53d`, run `git ls-tree -r --name-only 46b9eed53d src/Sindri/Aw.Sindri.Ui/Views`. Count the .axaml files by folder, including sheets and styles. Workflows has 6, NeedsYou has 6 and Boards has 0. Use the Boards integration (#4912) for the card host. Do not add a second board.

Inspect the following files with `git show 46b9eed53d:<path> | nl -ba`.

| Entry | Source | Existing behavior |
|---|---|---|
| Selected card | `src/Sindri/Aw.Sindri.Core/Boards/BoardCardRow.cs:14–18` | PrimaryPr, HandsOff and Version identify the binding and automation state. |
| Workflows | `src/Sindri/Aw.Sindri.Ui/Views/Workflows/WorkflowsPage.axaml:93–141` | Templates and Rows supply the visible detail. |
| Owner question | `src/Sindri/Aw.Sindri.Core/NeedsYou/NeedsYouRows.Question.cs:11–19` | ForWorkflowQuestion constructs a row. |
| Inbox | `src/Sindri/Aw.Sindri.Host/Endpoints/GetNeedsYouEndpoint.cs:10` | GET /sindri/needs-you reads the inbox. |
| Decision controls | `src/Sindri/Aw.Sindri.Ui/Views/NeedsYou/NeedsYouPage.axaml:122–152` | Card details and actions share the current selection. |

## Proposed interaction

Open the proposed revision from its card and inspect typed connections in Workflows. Link a retry to its existing child run. Display each source output, destination input, expected type and granted effect. Mark unresolved bindings at their consuming node. Keep the active revision visible for comparison.

An output containing free text feeds a revision input. Follow the mismatch to its source and preview a corrected binding. A type mismatch disables the activation request. Successful validation allows an owner to inspect a draft without starting a run.

Offer review of the validated draft. Bind the decision to the graph digest and invalidate it after any edit. Keep the same card ID through navigation. Restore keyboard focus on return. Use text labels for status. Do not rely on color.

## Reference image

`shots/current.png` is a byte-identical copy of `46b9eed53d:docs/superpowers/specs/2026-10-20-sindri-ui-f3-redesign/screens/workflows-list-900.png`. This archived design fixture illustrates the existing interaction. It predates this proposal. It does not demonstrate the proposed behavior.

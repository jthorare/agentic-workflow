# The board on the phone

The Boards tab of `src/Sindri/Aw.Sindri.Ui.Phone`. [sindri-ui.md](sindri-ui.md) covers the rest of the phone app.

## What a card shows

`CardLook` makes the desktop's `BoardCardViewModel` from each served card. So both apps show the same step rail, status and run steps.

## Columns view

From 700 points "Columns view" shows the columns side by side. Each column draws only the cards in view. When you fold the phone, it shows the list with the same card.

## Sheets

- Each `BoardSheet` lies in the home page's `ModalSheetHost`. It keeps typed text while the link is away, and asks before it drops that text.
- These writes go through `BiometricGate` first: a merge, a removed card, an archived board and each change of a board's automation. A phone without a passcode can't send them.
- `CardMergeSheet` sends the pull request, commit and base that the person saw when they said yes.

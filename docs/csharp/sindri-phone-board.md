# The board on the phone

The Boards tab of `src/Sindri/Aw.Sindri.Ui.Phone`. [sindri-ui.md](sindri-ui.md) covers the rest of the phone app.

## What a card shows

`CardLook` makes the desktop's `BoardCardViewModel` from each served card. So both apps show the same step rail, status and run steps.

## Answering and merging on a card

- **The question leads.** `NeedsYouDoor` finds the card's row in Needs You, and `PhoneBoardCard.Waiting` is that same `NeedsYouCard`. So an answer on the card passes the owner check and the check that the question still waits. Why an answer didn't count shows under the board.
- **The choices come first.** `NeedsYouCardView` draws the card in both places. Under choices, "Write an answer" opens the text box.
- **Merge.** When Sindri counts the pull request as ready, "Merge…" stands right under the question. Else it stands with the pull request.
- **"Move to…"** opens a sheet with the columns, below what the agent said.

## Picking a board

One row holds the board's name and its columns, however many boards there are. On the closed phone "More" has the search and "Add card". A tap on the name opens `BoardPickerSheet`: the favorites, the boards opened last, then the rest, with a search box.

- **Known boards**: `BoardPicks` keeps the ids of the last 5 opened boards and of the favorites for each computer. The tab asks for the last one first.
- **Going back**: `RecentBoards` holds the last 6 boards that were read. Such a board draws at the tap, before Sindri answers.
- **What waits**: Sindri serves no count for each board. While the picker is open it reads the boards one after the other, and skips those read in the last minute. Closing it stops that.

## Moving a card

The card stands in its new column from the tap on. When Sindri refuses the move, the card goes back and the page says why.

## Columns view

From 700 points "Columns view" shows the columns side by side. Each column draws only the cards in view. When you fold the phone, it shows the list with the same card.

## Sheets

- Each `BoardSheet` lies in the home page's `ModalSheetHost`. It keeps typed text while the link is away, and asks before it drops that text.
- These writes go through `BiometricGate` first: a merge, a removed card, an archived board and each change of a board's automation. A phone without a passcode can't send them.
- `CardMergeSheet` sends the pull request, commit and base that the person saw when they said yes.

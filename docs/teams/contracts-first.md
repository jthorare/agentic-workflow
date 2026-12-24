# Contracts first

Most cards that wait for another card need only its shape, not its code. So on day one each team merges the shapes below. Then both sides build at the same time.

**What such a pull request holds:** the types, the routes with their answers, the field or the file format, and a stub. A stub refuses with a clear message, "not built yet", and never pretends that it worked. A button that would call it stays hidden. The text of the shape is in the seam files or in the card. A change of it follows the rule for seams ([protocol](protocol.md), section 5).

"Needs" in a card means: build against the shape as soon as it is on main. The card is done only when it was used with the real part. **The second table is the exception:** those cards wait for finished code.

## The shapes, by the team that merges them

| Team | Shape | Who builds against it |
|---|---|---|
| linux | L2: the field `recovery` (seam 4) | work W6; mac M6; linux L19 |
| linux | L3: the field `effect` in a workflow file (seam 5) | work W2, W11; linux L19 |
| linux | L4: the routes to wake an agent and to read a seat, the block's fields, `ICardMateBrief` (seams 1 to 3) | work W6, W8, W9, W10, W19, W20, W26; mac M6; linux L24, L45, L46, L48, L49 |
| linux | L6: the tag of a good version (seam 6) | work W12; linux L10 |
| linux | L9 and L11: the Start and Restart commands, and the state "going on" | work W16 |
| linux | L10: the file with the state of an update | mac M11 |
| linux | L16: `startedBySindri` in the terminal's first message | mac M7 |
| linux | L21 and L22: the order of the agents, and the list of agents and models with their limits | linux L24, L25, L26, L27; mac M14 |
| linux | L26: the question with its answers | mac M14 |
| linux | L48 and L49: the list of stages, and the chat of a mission | work W26, W27 |
| linux | L51: the format of a diagram | work W39 |
| work | W3: the settings of a shared board | work W5, W12, W16, W25 |
| work | W6: what a card needs next | mac M6; work W10, W20, W24, W32, W33 |
| work | W9 and W10: the card's Mate, and the one place to type | work W11, W20, W23, W40; linux L24, L25 |
| work | W11: the permission and the merge route (seam B) | work W29; mac M6 |
| work | W26: the rows and routes of a mission | work W27; linux L49 |
| work | W39: the page and its two read routes | work W40, W41; mac M15; linux L52 |

mac has none that another team waits for.

## Cards that wait for finished code

| Card | Waits for | Why |
|---|---|---|
| linux L2, then L21 | L1, then L2 and L3 | all change how a step goes on, in the same files |
| linux L8, L9 | L1 | a restart has to be harmless first |
| linux L7 | L2 and L3 | it replays runs that these two change |
| linux L10 | L1, L2, L3, L6, L7, L8, L9, and one quiet week | an update is a restart, and it must not stop work |
| linux L14 | L6, #5655, #5806 | it extends the same run |
| linux L23, L47 | L5; L23 also L21 | the same files of the Mate |
| linux L27 | L26 | one more answer on the same question |
| linux L28 | L24 and L25 in use | they may turn out to be enough |
| linux L30 | L17 and L33 | secrets stay inside first; the same script |
| linux L32 | L19 | the rule where a file may lie |
| linux L35, then L36, then L37 | L34, then the one before | the same gateway, and the guards come before the default |
| linux L44 | work W8 | it is tried with W8's real events |
| linux L52 | L51 in use | L51 has to draw two real packets first |
| work W4 | W3 | it uses the shared board for real |
| work W22 | linux L13 | a search is only fast after L13 |
| work W28 | W27 | screens on top of its screens |
| work W29 | W11, and for the merge linux L49 and #5222 | it merges |
| work W31, W32, W33, W36, W38; then W34 and W37 | W30; then W32 | the same style files |
| mac M8, then M9, then M10 | M1, then the one before | each is tried with a real release |

**The longest chain that is left:** L1, L2, L7, L10, and the quiet week before L10 is on by default. mac's M1, M8, M9, M10 is as long, without the week. So L1 and M1 start on day one, and only this goes before them: on linux the repair of a broken or red main, then L0, and on each team its contracts. The repair takes one helper, so the others start beside it.

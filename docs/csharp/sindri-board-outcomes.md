# Verified outcomes on a board

What the desktop app's [boards](sindri-ui.md) show as proven.

The app reads `GET /sindri/boards/{board}/outcomes` after each board read. An answer for another board, or an older one, is dropped.

- The top line shows `5/7 proven`, up to three chips such as `Page weight 65.8 KB → 9.4 KB`, and `+2 more`. The ratio lists every verified outcome. On a narrow line the chips go first, before the counts, and at the end the ratio reads `5/7`. A board that asks for no proof and has none shows nothing.
- A failed read shows `Outcomes unavailable — Retry`. The board stays as it is.
- When every card is done, a **Verified outcomes** list stands above the columns. It is at most 220 px high and scrolls.
- Each Done card and each row of the Finished fold has one badge. The first that holds wins: `Proof failed`, `Stale (HEAD moved)`, `Sign-off needed`, `Proven`, `Unproven`. On a board that asks for no proof, a card without one reads `Legacy (pre-gate)` in grey.
- A click on any of them opens the card's details at its proof (`FocusOutcomeCard`). It clears a filter that hides the card, and a line says so. A finished card opens read-only. `Esc` or the close button gives the focus back.
- The proof section has two lines for each outcome: the metric and its kind, then the values, the difference and `Open`. `Artifact pruned` means that Sindri doesn't keep the file.
- `SafeEvidenceOpener` opens pictures (`.png`, `.jpg`, `.jpeg`, `.webp`) and only shows `.json`, `.md`, `.txt` and `.log` files in Finder (`open -R`). It refuses every other kind, links and paths outside the proof's folder.

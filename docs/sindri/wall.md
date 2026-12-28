# Multi-Pane Live Wall (`Work -> Wall`, `G L`) & Rex Wall Sync

Work -> Wall hosts up to **12 simultaneous live agent panes** across both Rex (`RexTerminalPaneSource`) and tmux (`TmuxTerminalPaneSource`), with adaptive capture (`15 Hz` focused, `5 Hz` visible idle, `0 Hz` off-screen).

## Layouts

Toggle in the Wall toolbar (persisted in `preferences.json` via `WallLayoutStore`):

- **`Grid (CxR)`** (default; the button shows the real columns x rows, for example `Grid (2x4)` on 7 panes at a narrow width and `Grid (4x2)` on an ultrawide one): responsive tiled grid — 2 columns at narrow widths (`>= 680 px`), 3x2 on wide displays (`>= 1060 px`), and 4x2 (8 simultaneous visible panes) on ultrawide displays (`>= 1440 px`). Rows stretch to fill the Grid's height; a row is never shorter than 248 px, and the Grid scrolls only below that.
- **`Columns`**: full-height side-by-side horizontal strip (`MinWidth = 340 px` per pane).

## When the Wall is empty

The Wall shows the sessions of the picked board. A repo board with no Linear project holds the live sessions of its repo. Other boards hold the sessions linked to an open card, by the card, its PR or its issue.

With no session running, the Wall says to start one. With sessions running and none on the board, it says how many run and how to get one here: pick another board, or, for an agent that Sindri started or one in Rex, have it run `sindri session bind` with the card's issue or PR (in Rex with `--rex-block "$REX_BLOCK"`). No other session can bind.

## A session outside tmux and Rex

It gets a pane with no live output. The pane says where the session runs and that Sindri shows output for sessions in tmux or Rex. A tmux session whose pane Sindri has not found yet says that instead. A host Sindri could not tell reads "Unknown terminal".

## Keyboard Chords (Collision-Free)

| Action | macOS | Linux / Windows | Notes |
|---|---|---|---|
| Open `Work -> Wall` | `G L` | `G L` | Keeps `G U` on Setup (`PageId.Settings`) |
| Jump to pinned slot 1..9 | `Cmd+1`..`Cmd+9` | `Ctrl+1`..`Ctrl+9` | Calls `BringIntoView()`; slots never reorder live while typing |
| Previous / next pane | `Cmd+Shift+[` / `Cmd+Shift+]` | `Ctrl+Alt+PageUp` / `Ctrl+Alt+PageDown` | Preserves `Cmd+Opt+Left/Right` (`RegionStep`) |
| Next / previous pane (second chord) | ``Cmd+` `` / ``Cmd+Shift+` `` (through a macOS **Wall** menu: Next pane, Previous pane) | ``Ctrl+` `` / ``Ctrl+Shift+` `` | Also steps while a pane is zoomed. On macOS the menu's key equivalents stop AppKit from cycling windows with Cmd+backtick. On Linux and Windows Ctrl+backtick is also a terminal control character (tmux, vim): it steps the Wall even when a pane has focus |
| Zoom / unzoom active pane | `Cmd+Shift+Enter` | `Ctrl+Shift+Enter` | Restores prior pane focus on unzoom; preserves `Cmd+Shift+Z` Redo |
| Escape terminal PTY focus | `Cmd+Shift+L`, `F6`, `Shift+F6` | `Ctrl+Shift+L`, `F6`, `Shift+F6` | Moves focus to pane header / Wall toolbar (WCAG 2.1.2) |

`Waiting first` sorting runs only on initial load or when you click **Sort now**, so active slot numbers never shift while typing.

## Direct Horizontal Rex Wall Sync (`sindri board wall`)

```bash
sindri board wall <board> [--rebuild] [--json] [--no-start]
```

- Calls `rex` directly on a safe non-repo `PATH` with `--autostart=false --timeout 3s` (never `aw-meta-launch --viewer rex`).
- Validates board, session, socket, and Rex block IDs against `^[A-Za-z0-9][A-Za-z0-9_.:-]{0,127}$` (no `..`, no leading `-`).
- Creates `<board>-wall` via `rex new` and tiles tmux-backed panes horizontally via iterative `rex split --split=right --ratio round(100 * remaining / (remaining + 1))` (producing `75, 67, 50` for 4 equal columns).
- External non-tmux Rex blocks (`rexBlock != null, tmux == null`) are focused/listed separately and return partial-sync warning **`SND-BOARD-006`**.
- Exit codes: `0` synced, `1` control plane down or `SND-BOARD-005` (`rex` unavailable), `2` invalid input or refused (`SND-AUTH-002` / `SND-BOARD-404`).

## Rollback

Set `"wallViewEnabled": false` in `preferences.json` (`UiPreferences.WallViewEnabled = false`) to hide the `Wall` segment on Work and disable `G L`. `Work -> Board`, `Work -> List`, and Rex sessions continue unaffected.

# Agents page: terminal WebSocket

`GET /sindri/sessions/{provider}/{id}/terminal` is a WebSocket (spec `docs/superpowers/specs/2026-11-12-sindri-agents-page-design.md` §15.8). Every message, in and out, is a WebSocket text message holding JSON with a `t` field. The human token goes in the first message, never in the URL. Before the upgrade the route looks up the pane: a bad ref answers 400, a session with no tmux pane 409 SND-AGENT-015, a gone one 404 SND-AGENT-016, a plain (non-WebSocket) request 400, and a request with an `Origin` header 403: a loopback Origin (a local page) gets SND-API-008, and the loopback guard refuses any other Origin with a bare 403 before the route runs. One socket per open pane, and it targets one pane id `%N`. Closing it detaches and never stops the session. It writes no frame or key to a log or the ledger. Fixture: `tests/fixtures/terminal-ws/claude-session.jsonl` (one line per message: direction, milliseconds from open, message).

## Messages

| Kind | Direction | Payload | Limit |
|---|---|---|---|
| `hello` | in, first message | `{t, v: 1, token, cols, rows}` | must arrive 3 s after open, else close 1008. A bad token closes 1008 with SND-AUTH-002 |
| `ready` | out | `{t, v, host: {socket, session, pane}, startedBySindri, resizable}`, plus `readOnly: true` for a read-only preview (a Rex block that is not a live agent block). A tmux pane never names `readOnly` | one, after a good hello. `startedBySindri` is true for a session that Sindri launched and false for one the owner opened; a Sindri from before the field leaves it out, which a client reads as unknown. `resizable` is true when a `size` message resizes the window (a tmux session on Sindri's own server) and false otherwise: a tmux server Sindri did not create, or a Rex block. A Sindri from before the field leaves it out. On a read-only pane `key` and `paste` are refused. No route opens one yet (see [Rex blocks](#rex-blocks)) |
| `frame` | out | `{t, seq, rows: [ansi lines], cursor: {x, y}, w, h, alt, inMode, dead, back, hist}` whole screen each time (`dead` is 1 when the pane's process has exited). `rows` is always `h` lines. `back` is the offset the rows show (0 is the live screen) and `hist` is tmux's `#{history_size}` for the pane: 0 on the alternate screen | at most 15 a second with focus, 5 a second on screen without focus, none off screen (see `attention`); none when the screen is unchanged. A change of `hist` alone sends a frame |
| `key` | in | `{t, key}` with a name from the foreign list, or `{t, text}` for literal text | `text` at most 4 KiB; one message is one tmux call, a trailing `;` included |
| `scroll` | in | `{t, back}`, `back` an integer: rows above the live screen's top, 0 is live. Serve clamps it to 0..`hist` (a negative number is 0) and answers with a frame whose `back` is the clamped value. Rows come from `capture-pane -S -back -E -back+h-1`, never copy-mode. While `back` is above 0 and `hist` grows by k, `back` grows by k (the view stays on the same lines). Serve reads `hist` and the scrolled rows in one tmux command, and finds the view in them with that `hist`. When the view is not in them, it reads again with spare rows above the view, at least four times as many as were just printed (2000 at most). After three reads it sends the oldest rows it has. Once the history is full (within a tenth of tmux's `history-limit`), old rows drop off the top and `hist` stops counting new ones, so serve captures one pane height more above the view and moves `back` by the rows where the last frame's rows sit now; if they aren't found, `back` stays and the frame shows what is there. A `key`, `text` or `paste` sets `back` to 0; `size` keeps it and clamps it again. The client maps `Shift+PageUp` to `back + h` | On the alternate screen `back` stays 0 and a `scroll` is ignored; if the app enters it while `back` is above 0, the scroll state is dropped (the first alt frame says `back` 0, and leaving it lands on live) |
| `wheel` | in | `{t, delta, col, row}`, signed integer `delta` (positive up / back, negative down / towards live) and 1-based pointer cell `col`, `row` (0 defaults to center) | On the normal screen with history, adjusts `back` by `delta`. On the alternate screen (or when mouse reporting is active with no history), forwards SGR/X10 mouse wheel escape sequences (`#{mouse_any_flag}`) or `Up`/`Down` keys and wakes capture immediately |
| `paste` | in | `{t, text}` | at most 256 KiB, else close 1009 |
| `size` | in | `{t, cols, rows}`, 20 to 400 columns and 5 to 200 rows | on a foreign socket it only sets how Sindri draws; it never resizes the window. When the socket closes, the window goes back to the size of the last other view that set one and is still open. After the last such view it goes back to the size it had before the first. A size somebody else gave the window in the meantime stays |
| `attention` | in | `{t, state}`, `state` one of `focused`, `visible`, `hidden` | sets how often Serve captures the pane: 15, 5 or 0 times a second. A socket starts `focused`. A change makes one capture at once. While `hidden`, only a `key`, `paste`, `scroll` or a new `attention` makes a capture. Any other `state` is dropped |
| `ping` / `pong` | out / in | `{t}` | Serve pings every 15 s; no pong in 10 s closes the socket (view: Reconnecting). The 10 s include sending the ping, so a peer that takes no more bytes is let go too |
| `close` | out | WebSocket close code and reason | 4015 "SND-AGENT-015" (no pane), 4016 "SND-AGENT-016" (a finished scan or tmux itself says the session is gone), 4017 "SND-AGENT-020" (Sindri can't tell yet: no scan has finished, the last one couldn't look, tmux did not start or took over 5 s, or Rex does not answer; the reason is `SND-AGENT-020: ` and what could not be asked; the client tries again, and after a minute the desktop says that and offers Jump and Copy resume), 1001 (Serve stopping), 1008 (token), 1009 (message too big) |

Key names (foreign list, spec §15.2): `Enter`, `Escape`, `Tab`, `BTab`, `BSpace`, `DC`, `Up`, `Down`, `Left`, `Right`, `Home`, `End`, `PageUp`, `PageDown`, `F1` to `F12`, `C-a` to `C-z`, `M-a` to `M-z`. Any other name is dropped and gets no echo.

In a tmux pane, `key`, `text` and `paste` first leave copy mode: typing in Sindri jumps back to the live end, so `q`, space and the arrows from Sindri do not steer copy mode. Scrolling, the wheel, resizing and looking never leave it. This needs tmux 3.2 or later.

Serve reads the next message while it still types the one before. When the client closes the view or its connection is lost, what Serve has read is still typed, for at most 15 s, so a text is not left without its Enter. In every other end, what still waits is dropped at once: a revoked device, `sindri remote off`, Serve stopping, or a close by Serve. A revoke or `remote off` after the client's own close ends that typing too. The views of one session take turns to type, so a slow tmux does not join their lines. A view that waits 5 s for its turn closes with 4017 and types nothing, and so does a view with too much waiting (1024 messages or 4 MiB). At most 12 views are live at once; one more closes with 4019 (SND-AGENT-019). A view whose client has ended gives its live slot back at once; up to 12 such views may be finishing, and beyond that one keeps its slot until it is done.

Each paste goes through a tmux buffer of its own, `sindri-paste-<12 random hex digits>`, so two pastes on one tmux server never mix, also when two sockets paste into one pane. tmux deletes the buffer when the paste went through. When the paste fails or is cancelled, Serve deletes it.

A picture or a file that a person pastes or drops is not sent on this socket. The app keeps it with `POST /sindri/attachments` and then pastes its path here ([Giving an agent a file](../csharp/sindri.md#giving-an-agent-a-file)).

A client message with a `t` outside this table, or text that is not JSON, is ignored: the socket stays open and nothing is echoed. A newer client can send a message an older Serve does not know without dropping to Reconnecting.

## Rex blocks

A session that runs in Rex opens through the same route. `RexTerminalPaneSource` asks `rex api call server.status` for the server's Unix socket and keeps one connection to it open for the pane (`RexControl`, protocol `rex.control.v1`). The methods are the ones `rex api describe` documents: `block.method` with `format` and `write`, `client.key`, and `block.event`. Rex does not document how the messages are framed; that was read from `rex` 1.0.1.

- **Without the connection** (an older or newer Rex, or the connection broke) the pane uses `rex capture`, `rex send` and `rex send-key`, one process for each call. A pane whose connection broke stays with the CLI until it is opened again. Text that went out without an answer gets SND-AGENT-020 and is never typed twice.
- **Rate:** a capture every 350 ms with focus, every 1,500 ms on screen, none off screen. After a key, text or paste it captures at once and again after 15, 35, 70 and 140 ms (over the connection first after 3 and 8 ms), so an echo does not wait for the next capture.
- **Scrollback:** `hist` is the rows above the view, 10,000 at most. `scroll` and `wheel` cut other rows out of the last capture and ask Rex for nothing. Of a history over 256 KiB only the newest 512 KiB to 1 MiB is read, and up to 4 MiB while the view is scrolled back. Past that a scrolled view jumps.
- **Alternate screen:** `alt` is true and `hist` is 0. A `wheel` goes to the program: as a mouse report when it asked for the mouse, else as `Up` and `Down`. The CLI does not say which screen a block shows, so without the connection `alt` is false and such a `wheel` does nothing.
- **Paste:** bracketed over the connection. `rex send` has no bracketed paste, so with the CLI a paste is typed text.
- The cursor position is not real: it is always the start of the last row.
- The view has a read-only strip with an **Open in Rex** button. Nothing sets a session's Rex block, so the button never shows, and nothing listens to it.

## Later (#3381)

These are in the spec and not built:

- Binary output and input frames.
- Dropping older frames when 1 MiB is unsent (a slow reader today just reads each frame in turn).
- A cap of 200 `key` messages a second.
- Close 4001 "replaced" for a second socket on the same pane, and the **Take it back** view. Today two sockets on one pane both work.

## Latency rule (D14, keystroke to echo p50 <= 30 ms)

After each `key` message Serve runs one capture right away instead of waiting for the next tick, and skips that next tick, so the pane's rate (15 or 5 a second, see `attention`) holds.

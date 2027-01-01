# The phone app: Wall and terminal

The rest of the phone app is in [sindri-ui.md](sindri-ui.md).

## The line above a Wall pane

On the Wall, each pane keeps one line between the session's name and its terminal. It says what a waiting session waits for, then the repo ("Approve Bash? · shop"), from the same `GET /sindri/sessions` read, and is empty otherwise: when nothing waits, when the computer doesn't say what for, after a failed read and on a picture kept while the computer is away. The line is there with and without a question, so "Fit to phone" asks the computer for the same rows either way. In the typed pane it goes while the keyboard is up: the keyboard leaves few lines, and the terminal shows the question itself.

## How fast typing is

`scripts/phone-key-times.sh` taps one key 100 times in the `sindri-mac Duo` simulator, into a pane that runs `cat`. It prints p50 and p95 from the key to the picture and to the paint. It uses the desktop app's probe (`AW_SINDRI_TERMINAL_LATENCY`, `TerminalLatency`). The phone adds a second file, `<file>.frame`, with the times to the picture (`KeyTimes`). Neither file holds the typed text.

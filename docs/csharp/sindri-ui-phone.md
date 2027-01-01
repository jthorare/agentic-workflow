# Phone pages

Pages of the phone app that need more than a line in [sindri-ui.md](sindri-ui.md).

## The line above a Wall pane

On the Wall, each pane keeps one line between the session's name and its terminal. It says what a waiting session waits for, then the repo ("Approve Bash? · shop"), from the same `GET /sindri/sessions` read, and is empty otherwise: when nothing waits, when the computer doesn't say what for, after a failed read and on a picture kept while the computer is away. The line is there with and without a question, so "Fit to phone" asks the computer for the same rows either way. In the typed pane it goes while the keyboard is up: the keyboard leaves few lines, and the terminal shows the question itself.

## How fast typing is

`scripts/phone-key-times.sh` taps one key 100 times in the `sindri-mac Duo` simulator, into a pane that runs `cat`. It prints p50 and p95 from the key to the picture and to the paint. It uses the desktop app's probe (`AW_SINDRI_TERMINAL_LATENCY`, `TerminalLatency`). The phone adds a second file, `<file>.frame`, with the times to the picture (`KeyTimes`). Neither file holds the typed text.

## The Projects tab (`Projects/`)

`ProjectsViewModel` reads `GET /sindri/projects?all=true` and keeps one `PhoneProjectSheetViewModel` per project, so typed notes outlive a read, a fold and a dropped link.

The rules for views, groups and health words are the desktop's `ProjectRows`.

Adding a project, removing one and switching auto-triage go through `BiometricGate`. Notes and Hide don't: the version guards them, and `SND-PROJECT-409` shows the newer notes before a second save.

A triage action keeps its client id until Sindri took it, so a second tap never does it twice. `ProjectsTabRegistration` puts the page on the bar.

## The Reviews tab (`Reviews/`)

`ReviewsViewModel` reads `GET /sindri/reviews` and keeps one `PhoneReviewDetailViewModel` per pull request, so a typed review outlives a read, a fold and a dropped link. A page shows Sindri's kept copy first, then the newest. An answer that a later read overtook is dropped.

The diff (`PhoneDiffViewModel`) is one flat list of groups, files and blocks of 40 lines. `ReviewPatchView` is its page's only scroller, so it draws only the rows in view. A file shows 200 lines at a time. Each block scrolls sideways unless **Wrap** is on, and starts 24 points from the left edge, which iOS uses for its swipe back.

`ViewedFilesStore` keeps the viewed marks per pull request and commit, for the 50 commits marked last. The file is in the computer's folder beside its unsent texts.

A review, a comment on GitHub, a merge and the GitHub login go through `BiometricGate`. Each fixes the pull request, the commit and the text before the phone asks. `SND-REVIEW-011` keeps the text and holds the send until the person went back to the page. A merge goes through the board card that holds the pull request. The phone never calls `RunReviewAction`, which runs scripts on the computer.

## The phone's accessibility settings

The phone follows Increase Contrast and Reduce Motion while the app runs. Increase Contrast changes the text, button and border colours.
Selected controls and focused text boxes use a separate edge colour so they stay visible when the button fill darkens.
The app still requests the dark theme. `PhoneSettingsFollowTests` checks both palettes with explicit theme variants.
The terminal, fixed colours in Fluent styles and text dimmed by opacity keep their own rendering.
Reduce Motion stops the switch animation through the `reduce-motion` class. The waiting bar still moves.

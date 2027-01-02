# Phone evidence: `ui-evidence ios-run`

`ios-run` proves the phone app on the iPhone Duo simulator, folded and unfolded. It needs a Mac with Xcode 27.1 or newer. Sindri's manifest is
`docs/sindri/ui-evidence/ios-screens.json`.
The other commands are in [evidence.md](evidence.md).

## Command

| Command | Does | Exit codes |
|---|---|---|
| `ios-run <screens.json> <run-dir> [--repo dir] [--device name] [--app-build sha] [--poses closed,open] [--looks light,light-large,dark,dark-large] [--screens a,b] [--lock-timeout s]` | Deletes `<run-dir>/summary.json`; reads the phone screens manifest (a problem is a refusal); under the simulator lock and both locks of the other commands runs the manifest's capture program (build, install, fold, one picture and element tree per screen, pose and look, let go), then checks each frame's layout and decides its visual verdict ("Layout rules" and "The visual verdict" below). Writes `summary.json` and `report.md`; stdout is the summary | 0 every frame was captured, broke no layout rule and is `unchanged` or `looks-right` · 2 a frame failed (`looks-off`, `sloppy` and `unchecked` fail too) · 1 refused (usage, manifest) · 4 errored (the build, the simulator, the fold) · 75 lock busy |

## How it works

**Phone screens manifest** (`schema: "ui-evidence.ios-screens/1"`, unknown keys refused, AW-EVIDENCE-027):

| Field | Holds |
|---|---|
| `capture` | the repo's capture program and its arguments (`["scripts/ios-capture.sh"]`) |
| `screens[]` | `name` (the app's name of the screen, a `PhoneFixtures` key), `poses` (`closed`, `open`; both when absent), `looks` (`light`, `light-large`, `dark`, `dark-large`; `light` when absent), `shows` (the app's name of the screen, when `name` is another), `keyboard` (the text box that has the focus, with the keyboard up), `fold` (`box`, `draft`, `keeps`: see "Folding a running app"), `firstCard` (`within`: the list's name; `maxTop`: the lowest top edge of its first card, in points; `poses`) |
| `baselines` | the folder of approved frames, `<screen>-<pose>.png` (and `-<look>` when it isn't `light`), below the manifest's folder; absent: nothing is compared |
| `timeoutSeconds` | the limit of one call of the capture program; 1800 when absent (the first call builds the app) |

**The capture program** is called as `prepare [--device NAME]` (the last line of its output names the simulator), `pose closed|open`, `look <look>`,
`show <screen> [--keyboard <box> | --type <box> <draft>]`, `picture <png> <tree.json>` and `done`, with a folder for its own state in `AW_IOS_CAPTURE_DIR`. Exit 2 of `show` or `picture` says that the app didn't show the screen: that frame fails and the others go on.
Any other failure is an errored run. `done` is called after a failure and after Ctrl-C too, and closes the simulator when `prepare` opened it.
A Mac runs one simulator at a time. `ios-run` holds the lock `~/.agentic-workflow/locks/ios-sim` from before `prepare` until after `done`, and tells the program with
`AW_IOS_SIM_LOCK_HELD=1`. `scripts/ios-sim.sh`, the Mac box and the iOS skills take the same lock. When a simulator is open that no run holds, `prepare` names it and fails.
 `scripts/ios-capture.sh` builds and installs with `scripts/ios-sim.sh --install`.
`simctl` can't fold the phone, so the one UI test in `scripts/mac/hinge` sets `XCUIHinge.angle` (0 closed, pi open) and keeps running: the outer screen goes dark when the test
ends. The clock and the battery are fixed and the caret doesn't blink, so that only the app changes a picture.

**Large text** is iOS's `accessibility-medium`, 28 points for 17. iOS has no size of exactly 1.5x, and this is the first one over it.

**Folding a running app**: a screen with `fold` opens on the closed phone, `draft` is typed in `box`, and the phone is opened and closed again. The app is not started again. The
open frame is taken after the first fold and the closed one after the second. Each must still show the draft and every text in `keeps`, such as the title of the chosen card.

**Layout rules** (`PhoneLayout`, `PhoneStates`), over the element tree of `aw-ui-driver tree` and the picture of the same moment. No model takes part, and any finding fails the frame:

| `lint[].rule` | Fails when |
|---|---|
| `screen-size` | the app or the picture hasn't the pose's size: 466x678 or 951x669 points |
| `touch-target` | a control is under 44 points wide or high |
| `low-contrast` | the strongest pixel of an enabled text has under 4.5:1 contrast with the most common colour behind it |
| `sliced-text` | letters reach the last row of pixels of their text |
| `cut-by-screen` | a control or text that no list scrolls is partly outside the screen |
| `status-column` | a control or text reaches into the 84 points on the right that iOS keeps for the time and the battery |
| `keyboard` | the keyboard isn't up, or the box being typed in is behind it |
| `lost-on-fold` | the draft or a text of `keeps` is gone after a fold |
| `first-card` | the first card starts lower than `maxTop`, or the list shows none |
| `overlap`, `phone-overflow`, `unresolved-placeholder` | the page lint of `run` finds it, or a text says "coming soon" |

What an open sheet covers isn't judged. Text in the fade at the foot of a list isn't judged for contrast. A control or text that a scrolling list shows only in part has no size or last row to judge. `misaligned-edge` findings are in `advice[]` and fail nothing.

**The visual verdict** is the gate of `run`, per frame: the same pixels as the approved frame are `unchanged`, without a model. Both are compared at one pixel per point. Different pixels, or no approved frame, go to
one `judge visual-critique`. Without an answer the verdict is `unchecked`, and the frame fails.

**To approve frames**, look at each one, then copy it: `cp <run-dir>/at-1x/<frame>.png docs/sindri/ui-evidence/ios-baselines/`. The pull request shows the change.

**Run files**: `summary.json` (`schema: "ui-evidence.ios/1"`, `kind: "ios"`, `runId`, `startedAt`, `finishedAt`, `appBuild`, `device`, `manifestSha256`, `poses`, `looks`, `outcome`, `headline`,
`frames[]` with `name`, `pose`, `look`, `size`, `passed`, `problem`, `lint`, `advice`, `verdict`, `reasons`, `diffPercent`, `files` {`frame`, `tree`, `baseline`, `diff`}, then `invocations`, `refusal`, `error`), `report.md`, and per
frame a folder with the frame's name. `gh-publish` puts the frames in a table, closed beside open.

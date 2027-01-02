# Phone evidence: `ui-evidence ios-run`

`ios-run` proves the phone app on the iPhone Duo simulator, folded and unfolded. It needs a Mac with Xcode 27.1 or newer. Sindri's manifest is
`docs/sindri/ui-evidence/ios-screens.json`.
The other commands are in [evidence.md](evidence.md).

## Command

| Command | Does | Exit codes |
|---|---|---|
| `ios-run <screens.json> <run-dir> [--repo dir] [--device name] [--app-build sha] [--poses closed,open] [--screens a,b] [--lock-timeout s]` | Deletes `<run-dir>/summary.json`; reads the phone screens manifest (a problem is a refusal); under the simulator lock and both locks of the other commands runs the manifest's capture program (build, install, fold, one picture and element tree per screen and pose, let go), then checks each frame's layout and decides its visual verdict ("Layout rules" and "The visual verdict" below). Writes `summary.json` and `report.md`; stdout is the summary | 0 every frame was captured, broke no layout rule and is `unchanged` or `looks-right` · 2 a frame failed (`looks-off`, `sloppy` and `unchecked` fail too) · 1 refused (usage, manifest) · 4 errored (the build, the simulator, the fold) · 75 lock busy |

## How it works

**Phone screens manifest** (`schema: "ui-evidence.ios-screens/1"`, unknown keys refused, AW-EVIDENCE-027):

| Field | Holds |
|---|---|
| `capture` | the repo's capture program and its arguments (`["scripts/ios-capture.sh"]`) |
| `screens[]` | `name` (the app's name of the screen, a `PhoneFixtures` key), `poses` (`closed`, `open`; both when absent), `firstCard` (`within`: the list's name; `maxTop`: the lowest top edge of its first card, in points; `poses`) |
| `baselines` | the folder of approved frames, `<screen>-<pose>.png`, below the manifest's folder; absent: nothing is compared |
| `timeoutSeconds` | the limit of one call of the capture program; 1800 when absent (the first call builds the app) |

**The capture program** is called as `prepare [--device NAME]` (the last line of its output names the simulator), `pose closed|open`, `shoot <screen> <png> <tree.json>` and
`done`, with a folder for its own state in `AW_IOS_CAPTURE_DIR`. Exit 2 of `shoot` says that the app didn't show the screen: that frame fails and the others go on.
Any other failure is an errored run. `done` is called after a failure and after Ctrl-C too, and closes the simulator when `prepare` opened it.
A Mac runs one simulator at a time. `ios-run` holds the lock `~/.agentic-workflow/locks/ios-sim` from before `prepare` until after `done`, and tells the program with
`AW_IOS_SIM_LOCK_HELD=1`. `scripts/ios-sim.sh`, the Mac box and the iOS skills take the same lock. When a simulator is open that no run holds, `prepare` names it and fails.
 `scripts/ios-capture.sh` builds and installs with `scripts/ios-sim.sh --install`.
`simctl` can't fold the phone, so the one UI test in `scripts/mac/hinge` sets `XCUIHinge.angle` (0 closed, pi open) and keeps running: the outer screen goes dark when the test
ends. The clock, the battery, the light look and the text size are fixed, so that only the app changes a picture.

**Layout rules** (`PhoneLayout`), over the element tree of `aw-ui-driver tree` and the picture of the same moment. No model takes part, and any finding fails the frame:

| `lint[].rule` | Fails when |
|---|---|
| `screen-size` | the app or the picture hasn't the pose's size: 466x678 or 951x669 points |
| `touch-target` | a control is under 44 points wide or high |
| `low-contrast` | the strongest pixel of an enabled text has under 4.5:1 contrast with the most common colour behind it |
| `sliced-text` | letters reach the last row of pixels of their text |
| `first-card` | the first card starts lower than `maxTop`, or the list shows none |
| `overlap`, `phone-overflow`, `unresolved-placeholder` | the page lint of `run` finds it |

A control or text that a scrolling list shows only in part has no size or last row to judge. `misaligned-edge` findings are in `advice[]` and fail nothing.

**The visual verdict** is the gate of `run`, per frame: the same pixels as the approved frame are `unchanged`, without a model. Different pixels, or no approved frame, go to
one `judge visual-critique`. Without an answer the verdict is `unchecked`, and the frame fails.

**To approve frames**, look at each one, then copy it: `cp <run-dir>/*/*-closed.png <run-dir>/*/*-open.png docs/sindri/ui-evidence/ios-baselines/`. The pull request shows the change.

**Run files**: `summary.json` (`schema: "ui-evidence.ios/1"`, `kind: "ios"`, `runId`, `startedAt`, `finishedAt`, `appBuild`, `device`, `manifestSha256`, `poses`, `outcome`, `headline`,
`frames[]` with `name`, `pose`, `size`, `passed`, `problem`, `lint`, `advice`, `verdict`, `reasons`, `diffPercent`, `files` {`frame`, `tree`, `baseline`, `diff`}, then `invocations`, `refusal`, `error`), `report.md`, and per
frame a folder `<screen>-<pose>/`. `gh-publish` puts the frames in a table, closed beside open.

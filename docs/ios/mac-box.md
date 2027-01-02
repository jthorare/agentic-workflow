# The phone app on your Mac

New Mac? Start with [first-run.md](first-run.md).

Two tools use your Mac, so GitHub never builds for iOS:

- `scripts/ios-sim.sh` opens the phone app in a simulator. One command, for you.
- The Mac box (`scripts/mac/macbox.sh`) checks pull requests in the simulator and reports on GitHub.

Neither one signs anything or needs an Apple account. The TestFlight release has its own page: `docs/ios/testflight.md`.

## Try the app in a simulator

```bash
bash scripts/ios-sim.sh --check   # prints what is missing, each with the command that installs it
bash scripts/ios-sim.sh           # builds, opens the app, prints what to try; Return closes the simulator
bash scripts/ios-sim.sh --keep    # the same, and leaves the simulator open
```

A Mac runs one simulator at a time. A second run waits until the first one closes its simulator. One you left open with `--keep` stops the
next run with a message, until you close it: `xcrun simctl shutdown <udid>`. Without a terminal, as in an agent's call, the simulator closes at once unless you pass `--keep`.

The first run on a new Mac needs three things:

1. Xcode, opened once. The .NET iOS workload builds with exactly one Xcode version. `--check` compares the two.
2. The .NET SDK that `global.json` pins.
3. The iOS workload for your Xcode version. Run `dotnet workload install ios --version 10.0.405.2` for Xcode 27.3 or use `--version 10.0.403` for Xcode 27.1.

The app opens on an iPhone Duo simulator when there is one. The box makes its own simulator from the Duo too, and its pictures show the screen that is on.

If the workload wants another Xcode than yours, put that Xcode next to the first one. Then set `DEVELOPER_DIR=/Applications/<that Xcode>.app/Contents/Developer` in front of the command.

## A test computer for the app

`scripts/ios-test-computer.sh` makes this Mac look like a second computer to the app in the simulator. It is a test Sindri with its own home, ports and tmux folder, and its own ssh server on `127.0.0.1`. Your own Sindri, `~/.ssh` and Remote Login stay as they are. The test Sindri has stand-in agents only, and gets no token or key of yours.

```bash
~/.agentic-workflow/bin-r1b/heavy --light dotnet build src/Sindri/Aw.Sindri.Host   # once, and after an update
~/.agentic-workflow/bin-r1b/heavy --light dotnet build src/Sindri/Aw.Sindri.Cli    # the same
bash scripts/ios-test-computer.sh start
bash scripts/ios-test-computer.sh status
bash scripts/ios-test-computer.sh stop      # ends it and removes its folder, with its cards
```

Connect the app:

1. Run `bash scripts/ios-sim.sh --keep`.
2. In the app, add a computer with the host, port and user that `status` prints. Type any text as the password. Compare the fingerprint with `ssh-keygen -lf <folder>/ssh/host_key.pub`, not with the file the app names. The server takes keys only, so the app offers "Use a key".
3. Tap "Copy line". Add the line to the file that `status` names: `xcrun simctl pbpaste booted >> <that file>; echo >> <that file>`.
4. Tap "Connect".

The folder is `~/.agentic-workflow/teams/mac/test-computer`. Its `bin/sindri` is the CLI of the test Sindri and of no other. For example, `.../bin/sindri board list`. It has one stand-in terminal to read and type into. A stand-in stops after each answer. So a message to it is delivered at once and never waits. A question for Needs You is a workflow with one `ask_owner` step:

```bash
S=~/.agentic-workflow/teams/mac/test-computer/bin/sindri
"$S" wf create ask --file ask.json && "$S" wf activate ask && "$S" wf run ask
```

```json
{"version":1,"name":"ask","nodes":[{"id":"start","type":"manual","config":{}},{"id":"ask","type":"ask_owner","config":{"question":"Ship it?","choices":["yes","no"]}}],"edges":[{"from":"start","to":"ask"}]}
```

`stop` names the programs it can see that still use the folder and that `start` did not record. It can miss a detached one. End what it names yourself, then run `stop` again.

It is not a sandbox. Whoever holds a key in its `authorized_keys` file has a shell as your user, so add only the key of the simulator. sshd starts the forced command through your login shell, so zsh reads your real `~/.zshenv` before the clean environment begins. The user name shows on the app's screens: keep it out of pictures that leave the Mac.

## Set up the Mac box

1. Sign in to GitHub with a fine-grained token that can only read this repo (code, pull requests, issues): `gh auth login`.
2. Run `bash scripts/mac/macbox.sh install`. It copies the scripts and an example config to `~/.aw-macbox`. It starts nothing.
3. Put your GitHub login in `ALLOWED_AUTHORS` in `~/.aw-macbox/config`. An empty list runs nothing.
4. Create the label once, from your own login: `gh label create for:mac`. With `POST_REPORTS=1`, also `mac:pass` and `mac:fail`.
5. Run `bash scripts/mac/macbox.sh selftest`. It names what is wrong and the fix.
6. Run `bash scripts/mac/macbox.sh start`. The box now runs in the background, and again after each login.

| Command | What it does |
|---|---|
| `macbox.sh status` | Says if the box is alive, what it runs now and why it waits |
| `macbox.sh pause`, `resume` | Takes no new job, goes on |
| `macbox.sh uninstall` | Stops it, removes the agent and its simulator, keeps the config and results |

## Ask for a check

Open an issue with the label `for:mac` and the full commit id in the title. The body is never read.

```bash
gh issue create --label for:mac --body "" --title "[validate] #<PR> $(gh pr view <PR> --json headRefOid -q .headRefOid)"
```

`[validate] main` checks the newest commit of main. That run also becomes the list of reds main already has, so a PR is not blamed for them.

A job builds the app, runs the test projects in `TEST_PROJECTS` and opens the app on each screen in `SCREENS`. With `WALK=1` it also taps through the app with the steps in `scripts/mac/walk.txt`. The report and the pictures stay on the Mac, in `~/.aw-macbox/runs/<commit>` (`report.md` and `shots`). `macbox.sh status` says when a job finished. You close the issue, or the Mac session does (`mac-handoff.md`).

A problem of the Mac itself posts and labels nothing. The box pauses, and `status` says what to fix. Examples are a wrong Xcode, no network or a full disk. After a full disk it goes on by itself.

## Keep a Claude session at work on the Mac

The box builds and tests. A paused box, a red run or any other request needs someone who can think. `macbox.sh agent start` starts one Claude session for that, and the box keeps it at work. It is off until you start it.

1. Install `tmux` and sign in to `claude`.
2. Run `bash ~/.aw-macbox/bin/macbox.sh agent start`. It refuses with `POST_REPORTS=1`, unless the config has `LET_A_STOLEN_TOKEN_ORDER_THE_AGENT=1`. It also refuses a `gh` token that says it can push (`LET_THE_AGENT_HOLD_A_TOKEN_THAT_PUSHES=1` allows it). Nothing else stops a push.
3. Open the session with the `tmux` command it prints. Answer Claude's first questions: it asks if it may trust the folder, and before it runs `macbox.sh`. Choose "don't ask again" for `macbox.sh next` and `macbox.sh agent`, or the session waits for you at every step.

The session works on one thing at a time: a paused box, then a red run, then an open `for:mac` issue whose title is not one of the two the box takes. `[validate] main <full sha>` is such a title. The issue needs an author in `ALLOWED_AUTHORS`, a title nobody changed and a text no one else edited.

| What happens | What the harness does |
|---|---|
| A turn ends with work left | It refuses the stop and says what to do |
| A turn ends with nothing to do | The session waits. New work wakes it, and waiting costs nothing |
| The conversation is compacted | It puts back the rules, the item and the last step, from disk |
| The session sits idle for 10 minutes with work open | The box types one fixed line into it |
| Claude crashes | The box starts the same session again, 3 times at most |
| A usage limit | The box waits until the limit resets, then types the line |
| Claude asks a question, or your text is in the input box | It types nothing and sends you one notification |

**It can't run away.** Three wake-ups without progress, 12 in all or 4 hours of work on one item, and the item waits for you. It comes back when you run `agent start`, when its issue is edited or when its run has another result. The counts stay with the item, also after a restart of the Mac. The box wakes the session 60 times a day at most. `AGENT_WAKES_PER_DAY` changes that.

**A build's text is marked.** This repo is public, so a log or a test name can be written to steer this session. `next` and `status` use the box's own words. `macbox.sh agent show` gives a summary and the paths, and puts raw lines inside `<untrusted>`. The session's file tool can't read the logs and reports of runs. The mark is an instruction to a model, not a wall.

**It asks like any other session.** The harness passes no flag that skips permission questions and allows nothing by itself. Its hooks are in a settings file that only this session gets. Your own `~/.claude/settings.json` stays as it is, so what you allow there holds here too.

`macbox.sh status` shows what the session does and what needs you. `macbox.sh agent stop` ends it. The item stays on disk, and `agent start` goes on with it.

## Who can start a job

This repo is public, and a job runs as you on your Mac. A job starts only when all of these hold:

1. The author of the issue is in `ALLOWED_AUTHORS`.
2. The title is exactly `[validate] #<PR> <full commit id>` or `[validate] main`, and nobody changed it since.
3. The PR is open, and its branch is in this repo. A fork never runs.
4. The head of the PR is the commit in the title.

The box asks GitHub when it reads the queue, and again right before it writes the files. If GitHub does not answer, nothing runs.

**The box trusts main.** It takes its own scripts from main before each pass, and `[validate] main` builds main. The TestFlight release does the same. Whoever can merge to main can run code on your Mac, with nobody asking you again.

## What a job can reach

A job runs the code of the PR. These things hold back the build and the tests. They don't hold back the app: the simulator starts it outside the profile, so it can read what your macOS user can read.

- It gets a fresh copy of the files without `.git`, so it can't change what the box fetches or runs.
- In `~/.aw-macbox` it can write only that copy and its test results. It can't change the box's scripts, its sandbox profile, its report or the Claude session's settings.
- The box's own `git` reads no config of yours. A job that changes your `~/.gitconfig` can't send the box's fetch somewhere else.
- Their environment has no token, no ssh agent and nothing that names the folder of the signing key.
- A Seatbelt profile denies it the signing folder, `~/.ssh`, the login of `gh`, your keychain, `~/.claude.json` and the folders in `DENY_READ`. It also denies writing your git config and launchd agents, and connecting to tmux. The box tries the profile on a test file before each job and runs nothing if the read works. It also runs nothing if Xcode or .NET can't work under the profile. `SANDBOX=0` in the config turns the profile off; `status` then shows a warning every time.
- Only the build and the tests can't push. The app in the simulator runs outside the profile and reads what your macOS user reads. The build and the tests get no login: no token, no `~/.ssh`, no ssh agent, no keychain, and no `~/.git-credentials` or `~/.netrc`. A login you keep elsewhere is not covered: name its folder in `DENY_READ`.
- It uses its own simulator, `aw-macbox`, erased before each job. The job waits while another run in the same macOS account has a simulator open, and closes its own at the end. `status` names the run it waits for.

If you moved the signing folder with `AW_IOS_RELEASE_HOME`, set the same variable when you run `macbox.sh start`. The box puts it in its launchd agent, and refuses to start when it names no folder.

**What this does not stop.** The profile limits accidents. It is no barrier against hostile code. It allows everything it does not name, so a job can ask macOS services to start a process for it, and a process can outlive its job. The app runs outside the profile, so none of the rules above hold it. It can read your user's files, logins included. A job can also write most of your home folder, and other folders your user owns, such as Homebrew's. That includes your shell profile, `~/.dotnet` and the NuGet cache. Later runs use these. Seatbelt is also a tool Apple calls deprecated. So the real protection is the list in "Who can start a job": run only code of people you trust.

The test suite checks the profile's text. Only a Mac can show that Seatbelt keeps each rule, the keychain and tmux rules first of all.

**Use a separate macOS account.** It is the recommended setup: [first-run.md](first-run.md) has the steps. The box refuses to start in an account that holds the TestFlight release. `LET_PR_APPS_READ_MY_RELEASE_KEY=1` in the config allows it anyway. `selftest` warns about ssh keys, a git credentials file and a `gh` token that can push code.

**One account for everything** means this: the app of every pull request the box runs can read your files and keys. That includes the signing key, your ssh keys and your git login. With them it can upload a build as you, or push to `main`, and the box and the hourly release run what is on `main`. The owner lets sessions started by hand build in the normal account ([mac-handoff.md](mac-handoff.md)). That choice does not set the switch above.

## Off by default

- `AGENT_REVIEW=1` lets a headless `claude -p` look at the pictures after each run. It can only read. It writes `review.txt` next to the pictures. It uses your Claude plan.
- `POST_REPORTS=1` puts each report on its issue, adds `mac:pass` or `mac:fail` and closes it. It needs a token with write access to issues. A stolen token can then open issues in your name.

## Not proven yet

The test suites use stand-ins for Xcode, the simulator, launchd and GitHub. Only a Mac can prove these:

- The real build, and opening the app in the simulator.
- The walk: the UI driver inside an iPhone simulator. That is why `WALK` is 0.
- The Seatbelt profile with the iOS build tools. If the iOS tools can't run under it, the box pauses and says which one. It never turns the profile off by itself.
- The Claude session: a few hours with a real Claude, its sign-in when launchd starts it again, and the words of a real usage limit.
- The launchd agent: start at login, restart after a crash, and a clean stop.

`selftest` checks the sandbox and the simulator on your Mac.

## Siri and Shortcuts

The iOS host needs Xcode's `swiftc` and `appintentsmetadataprocessor`. Select the same Xcode for both tools and the .NET iOS workload.
The Mac box and the release job compile a small AppIntents import inside Seatbelt. The full build keeps module caches
under the runtime-specific intermediate directory.

From the repository root, check the callbacks and the bundled metadata on a Mac.

```bash
host=src/Sindri/Aw.Sindri.Ui.iOS.Host
mkdir -p artifacts
heavy --light xcrun swiftc -swift-version 6 -parse-as-library "$host/Intents/Swift/SindriBridge.swift" scripts/tests/ios/BridgeTests.swift -o artifacts/bridge-tests
heavy --light artifacts/bridge-tests
heavy --light bash scripts/ios-sim.sh --keep --device "iPhone Duo" --screen L4-siri-shortcuts
. scripts/mac/common.sh
app=$(aw_built_app "$PWD" "$IOS_PROJECT_DEFAULT" Debug iossimulator-arm64)
plutil -p "$app/Metadata.appintents/extract.actionsdata"
heavy --light python3 scripts/tests/ios/check-intents.py "$app"
```

Open Computers → Lock → Siri Shortcuts. Tap a phrase to copy it. With a test computer paired, quit Sindri and run
Check Needs You from Shortcuts. Repeat with an active link. Try Tell Mate with the app lock on and cancel the foreground prompt.
No message should arrive. Start Agent should open the form after the owner check and leave submission to the user.
Check the app's `.intents` subsystem and `siri` category in Console for durations. Messages and work titles stay out of the log.

## Widgets

The widget is Swift only, in `src/Sindri/Aw.Sindri.Ui.iOS.Widget`. The app's project compiles it with `build.sh` and puts it in `PlugIns`. `Shared/` is compiled into the app too: iOS
opens the app for a button only when the app has the button's action.

This check runs inside an open simulator (`bash scripts/ios-sim.sh --keep`). It reads a file, follows every button and measures each size at normal and at 1.5x text. With a folder it leaves a picture of each one.

```bash
widget=src/Sindri/Aw.Sindri.Ui.iOS.Widget
mkdir -p artifacts/widget
heavy --light xcrun --sdk iphonesimulator swiftc -D WIDGET_CHECK -parse-as-library -target arm64-apple-ios17.0-simulator \
  "$widget"/*.swift "$widget"/Views/*.swift "$widget"/Shared/*.swift scripts/tests/ios/WidgetTests.swift -o artifacts/widget/tests
xcrun simctl spawn booted "$PWD/artifacts/widget/tests" "$PWD/artifacts/widget"
```

On the Home Screen hold an empty place, tap **Edit**, then **Add Widget** and search for Sindri. On the Lock Screen hold the clock and tap **Customize**.

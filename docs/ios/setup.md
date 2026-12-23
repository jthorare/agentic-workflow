# Set up your Mac

Use this page once the Mac work is in main. It says what to run, in order, what each step changes and how to undo it. Nothing here runs until you run it, and nothing here has run on a real Mac yet.

## The one decision first: two macOS users

| macOS user | What runs there | What it holds |
|---|---|---|
| Yours | The simulator, the TestFlight release | Signing key, keychain, ssh keys, your git login |
| `aw-macbox`, a Standard user | The Mac box | One narrow GitHub token, nothing personal |

**Why.** The box builds code from pull requests and opens the app. The sandbox holds back the build and the tests. It does not hold back the app: the simulator starts it as your macOS user. As one user with the release, a pull request's app can read your signing key. A second user keeps them apart. Ports on this Mac stay shared between users.

## Have ready

- Xcode from the App Store, and admin rights on the Mac.
- For the box: a fine-grained GitHub token for this one repo. Give it read access to code and pull requests, and write access to issues.
- For TestFlight:
  - A paid Apple Developer Program account, with the Account Holder or Admin role.
  - The app's bundle id, registered, and the app made in App Store Connect.
  - An App Store Connect API team key with the Admin role. The `.p8` file downloads only once.
  - No certificate and no profile on the Mac: Apple signs at the upload ("cloud signing"). Not proven yet.
  - Your answer to Apple's export compliance question, `true` or `false`, for `release.conf`. The app uses ssh. The answer is your legal statement, so read Apple's page "Complying with Encryption Export Regulations".

## What stays off until you turn it on

| Thing | Off until | Recommendation |
|---|---|---|
| The box | `macbox.sh start`, with your login in `ALLOWED_AUTHORS` | On, in `aw-macbox` |
| Tapping through the app | `WALK=1` | Off until one run on your Mac works |
| Pictures read by Claude | `AGENT_REVIEW=1` | Off |
| The Claude session | `macbox.sh agent start` | Off: see "The Claude session" |
| Hourly TestFlight | `ios-release-agent.sh install` | Only after one upload by hand |

## Step 1: the app in a simulator (your user)

Follow [first-run.md](first-run.md), steps 1 to 7.

- **Changes:** Xcode, `~/.dotnet`, one `PATH` line in `~/.zshrc`, the iOS workload, a clone of the repo, the app on one simulator.
- **Undo:** delete `~/.dotnet`, that line and the clone. In Simulator: Device > Erase All Content and Settings.

## Step 2: the box's user

In **your** user:

```bash
chmod 700 ~
sudo xcodebuild -license accept && sudo xcodebuild -runFirstLaunch
brew install gh
```

Then System Settings > Users & Groups > Add User: a **Standard** account `aw-macbox`. Don't sign in to an Apple account or iCloud in it. Switch to it, and stay signed in to yours.

In **aw-macbox**:

```bash
echo 'eval "$(/opt/homebrew/bin/brew shellenv)"' >> ~/.zprofile
echo 'export PATH="$HOME/.dotnet:$PATH"' >> ~/.zshrc
eval "$(/opt/homebrew/bin/brew shellenv)"; export PATH="$HOME/.dotnet:$PATH"
git clone https://github.com/jthorare/agentic-workflow.git && cd agentic-workflow
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install-box.sh && bash /tmp/dotnet-install-box.sh --jsonfile global.json
dotnet workload install ios
gh auth login    # paste the box's token, not your own login
bash scripts/ios-sim.sh --check
```

A Standard user can't use `sudo`. When a check asks for `sudo`, run that line in your user.

- **Changes:** a new macOS user. Your home folder closes to other users.
- **Undo:** delete the user in System Settings. `chmod 750 ~` puts back the usual macOS mode.

## Step 3: the box (in aw-macbox)

```bash
bash scripts/mac/macbox.sh install
open -e ~/.aw-macbox/config          # put your GitHub login in ALLOWED_AUTHORS
bash scripts/mac/macbox.sh selftest
bash scripts/mac/macbox.sh start
bash scripts/mac/macbox.sh status
```

Create the labels once, in your user: `gh label create for:mac; gh label create mac:pass; gh label create mac:fail`.

- **Changes:** `~/.aw-macbox`, one launch agent in `~/Library/LaunchAgents`, a simulator named `aw-macbox`.
- **Undo:** `bash ~/.aw-macbox/bin/macbox.sh uninstall`, then delete `~/.aw-macbox`. Revoke the token on GitHub.
- The box runs only while `aw-macbox` is signed in. Sign in again after each restart.
- Its notifications show only in its own user. Look at it with `status`, or at the request's issue.

## Step 4: TestFlight (your user)

Do "One-time setup" in `docs/ios/testflight.md`, then:

```bash
bash scripts/ios-release.sh --dry-run   # builds, uploads nothing, needs no key
bash scripts/ios-release.sh             # the first upload
bash scripts/ios-release-agent.sh install
```

- **Changes:** `~/.aw-ios-release` with your key and config, one launch agent, one build in TestFlight per new green commit of main.
- **Undo:** `bash scripts/ios-release-agent.sh uninstall`, delete `~/.aw-ios-release`, revoke the key under Team Keys. In App Store Connect you can expire a build, but you can't reuse its number.
- The release runs main's code with your key. Whoever can merge to main can use it.

## The Claude session

It is part of the box, so it runs in the box's user. A pull request's app can read what that user holds, its Claude login too. Don't give that user a login that can push. So the session can look and report, but it can't push.

The box's token is yours, so the same app could open an issue in your name. With the session off, such an issue can only ask the box to check a commit. With the session on, it can give the session orders. That is why the recommendation is off.

## Only a Mac proves it

Tick each line when you see the expected result.

The box, in `aw-macbox`:

- [ ] `selftest` ends with Seatbelt "stops a job from reading the denied folders, and the iOS tools run under it".
- [ ] A `[validate] main` issue: the app builds, the pictures are in `~/.aw-macbox/runs/<commit>/shots`, the issue closes with `mac:pass`.
- [ ] After `sudo reboot` and a new sign-in of `aw-macbox`, `status` says `box: runs`.
- [ ] With your user in front and `aw-macbox` in the background, a job still builds and takes pictures.

The box's sandbox. `selftest` writes the profile. Run each line in `aw-macbox` with `P=~/.aw-macbox/job.sb`:

| Done | Command | Expected |
|---|---|---|
| [ ] | `mkdir -p ~/.ssh; sandbox-exec -f $P /bin/ls ~/.ssh` | `Operation not permitted` |
| [ ] | `sandbox-exec -f $P /bin/ls ~/.claude ~/.codex ~/.aws ~/.gnupg` | `Operation not permitted` for each folder that exists |
| [ ] | `sandbox-exec -f $P /bin/sh -c ': >> ~/.gitconfig'` | `Operation not permitted`, also when the file is a link |
| [ ] | `sandbox-exec -f $P /usr/bin/touch ~/Library/LaunchAgents/aw-check` | `Operation not permitted` |
| [ ] | `sandbox-exec -f $P "$(command -v gh)" auth status` | Not signed in, or an error. It must not show the account |
| [ ] | `tmux new -d -s aw-check; sandbox-exec -f $P "$(command -v tmux)" ls` | An error, not the session list. Then `tmux kill-session -t aw-check` |
| [ ] | `sandbox-exec -f $P /usr/bin/ssh-add -l` | It can't connect to the agent |

The release, in your user. The dry run writes its profile: `P=~/.aw-ios-release/build.sb`.

| Done | Command | Expected |
|---|---|---|
| [ ] | `bash scripts/ios-release.sh --dry-run` | It builds under the profile and says what it would upload |
| [ ] | `sandbox-exec -f $P /usr/bin/head -c 1 ~/.aw-ios-release/release.conf` | `Operation not permitted` |
| [ ] | `sandbox-exec -f $P /bin/ls ~/.ssh ~/.claude ~/.codex ~/.aws` | `Operation not permitted` for each folder that exists |
| [ ] | `sandbox-exec -f $P /bin/sh -c ': >> ~/.gitconfig'` | `Operation not permitted` |
| [ ] | `bash scripts/ios-release.sh` with `ITSAppUsesNonExemptEncryption=` empty | It refuses and builds nothing |
| [ ] | The first real upload | The log says `Upload succeeded` and TestFlight shows the build |
| [ ] | One hour after `ios-release-agent.sh install` | `status` shows a new outcome |

A line that does not give the expected result is a bug. Stop that part with its `uninstall` and report it.

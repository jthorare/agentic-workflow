# Set up your Mac

> **Warning.** The Mac box builds code from pull requests and opens the app in a simulator. The sandbox holds back the build and the tests. It does **not** hold back the app: the app reads what its macOS user reads. So run the box as its own macOS user, never as the one with your signing key.

Nothing here runs until you run it, and nothing here has run on a real Mac yet.

## The recommended setup

| Who | What runs there | What it holds |
|---|---|---|
| Your macOS user | The simulator, the TestFlight release | Signing key, keychain, ssh keys, your git login |
| A second macOS user, `aw-macbox` | The Mac box | A token of yours that can only read this repo |

The box reads requests from GitHub and keeps its reports on the Mac. The Claude session and the reports on GitHub stay off.

**With one macOS user instead**, a pull request's app can read that user's files and keys, the signing key too. The box and the hourly install refuse until you set `LET_PR_APPS_READ_MY_RELEASE_KEY=1`. Set it in `~/.aw-macbox/config` for the box and in `~/.aw-ios-release/release.conf` for the hourly install ([What stays off](#what-stays-off-until-you-turn-it-on)). The steps below assume two users.

## Have ready

- Xcode from the App Store, and admin rights on the Mac.
- Homebrew.
- For TestFlight:
  - A paid Apple Developer Program account, with the Account Holder or Admin role.
  - The app's bundle id, registered, and the app made in App Store Connect.
  - An App Store Connect API team key with the Admin role. The `.p8` file downloads only once.
  - No certificate on the Mac: Apple signs at the upload ("cloud signing"). Not proven yet.
  - Your answer to Apple's export compliance question: `true`, `false` or `ask`. The app uses ssh. The answer is your legal statement, so read Apple's page "Complying with Encryption Export Regulations".

## A. Try the app (your user)

1. Follow [first-run.md](first-run.md), steps 1 to 7.

## B. Make the box (in order)

1. **Your user:** close your home folder to other users.

```bash
chmod 700 ~
```

2. **Your user:** accept Xcode's license and let it finish its first start.

```bash
sudo xcodebuild -license accept && sudo xcodebuild -runFirstLaunch
```

3. **Your user:** install the GitHub tool.

```bash
brew install gh
```

4. **Your user:** System Settings > Users & Groups > Add User. Make a **Standard** account `aw-macbox`. Don't sign in to an Apple account or iCloud in it.
5. **Your GitHub account:** make a fine-grained token for this one repo. Give it read access to code, pull requests and issues, and nothing else.
6. Switch to `aw-macbox`. Stay signed in to yours.
7. **Box user:** put the tools on the `PATH`.

```bash
echo 'eval "$(/opt/homebrew/bin/brew shellenv)"' >> ~/.zprofile
echo 'export PATH="$HOME/.dotnet:$PATH"' >> ~/.zshrc
eval "$(/opt/homebrew/bin/brew shellenv)"; export PATH="$HOME/.dotnet:$PATH"
```

8. **Box user:** get the code.

```bash
git clone https://github.com/jthorare/agentic-workflow.git && cd agentic-workflow
```

9. **Box user:** get .NET and its iOS tools.

```bash
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install-box.sh && bash /tmp/dotnet-install-box.sh --jsonfile global.json
dotnet workload install ios --version 10.0.405.2   # Xcode 27.3. For Xcode 27.1, use --version 10.0.403
```

10. **Box user:** sign in to GitHub with the token of step 5, not with a browser sign-in: that one can push.

```bash
gh auth login
```

11. **Box user:** check the tools. When a fix needs `sudo`, run that line in your user.

```bash
bash scripts/ios-sim.sh --check
```

12. **Box user:** copy the box's files.

```bash
bash scripts/mac/macbox.sh install
```

13. **Box user:** in the config, set `ALLOWED_AUTHORS` to your GitHub login. Leave `POST_REPORTS=0`.

```bash
open -e ~/.aw-macbox/config
```

14. **Box user:** check, then start.

```bash
bash scripts/mac/macbox.sh selftest
bash scripts/mac/macbox.sh start
bash scripts/mac/macbox.sh status
```

15. **Your user:** make the label once.

```bash
gh label create for:mac
```

The box takes its own scripts from `main` before each pass, so whoever can merge to `main` can change what runs in `aw-macbox`.

To ask for a check, open a `[validate]` issue from your user ([mac-box.md](mac-box.md)).

**Where the results are.** They stay on the Mac, and the box's notifications show only in `aw-macbox`. Switch to it and run `bash ~/.aw-macbox/bin/macbox.sh status`. The report and the pictures are in `~/.aw-macbox/runs/<commit>`. Then close the issue.

**Optional: results on GitHub.** Set `POST_REPORTS=1` and give the token write access to issues. Risk: whoever steals that token can open issues in your name. Never use it with the Claude session on.

## C. TestFlight (your user)

1. Do "One-time setup" in `docs/ios/testflight.md`. It asks for your encryption answer in `release.conf`. Then turn on the rights of the app and its widget ("The app's rights" there): the App Group `group.<BUNDLE_ID>` and the id `<BUNDLE_ID>.widget`.
2. Build and test once without uploading. This needs no key.

```bash
bash scripts/ios-release.sh --dry-run
```

3. Upload once by hand.

```bash
bash scripts/ios-release.sh
```

4. Turn on the hourly run.

```bash
bash scripts/ios-release-agent.sh install
```

The release runs main's code with your key. Whoever can merge to main can use it.

## What each part changes, and how to undo it

| Part | Changes | Undo |
|---|---|---|
| A | `~/.dotnet`, one `PATH` line, the iOS workload, a clone | Delete them. In Simulator: Device > Erase All Content and Settings |
| B | A macOS user; your home folder closes to others | Delete the user. `chmod 750 ~` puts back the usual macOS mode |
| B, step 14 | `~/.aw-macbox`, one launch agent, a simulator | `bash ~/.aw-macbox/bin/macbox.sh uninstall`, delete `~/.aw-macbox`, revoke the token |
| C | `~/.aw-ios-release`, one launch agent, builds in TestFlight | `bash scripts/ios-release-agent.sh uninstall`, delete the folder, revoke the key. A build can be expired, not removed |

## What stays off until you turn it on

| Thing | Off until | Recommendation |
|---|---|---|
| Reports, labels and closing on GitHub | `POST_REPORTS=1` | Off |
| Tapping through the app | `WALK=1` | Off until one run on your Mac works |
| Pictures read by Claude | `AGENT_REVIEW=1` | Off |
| The Claude session | `macbox.sh agent start` | Off |
| The Claude session with reports on | `LET_A_STOLEN_TOKEN_ORDER_THE_AGENT=1` | Off |
| Box and release in one user | `LET_PR_APPS_READ_MY_RELEASE_KEY=1` | Off. Without it the box and the hourly install refuse |
| Hourly TestFlight | `ios-release-agent.sh install` | Only after one upload by hand |

**If you turn the Claude session on:** it runs in the box's user. A pull request's app can read that user's Claude login and use your Claude plan. Nothing stops the session from pushing with a login its user has, so give that user no login that can push. It refuses to start with `POST_REPORTS=1`, or with a `gh` token that says it can push. A fine-grained token says nothing about itself, and `git` can hold a login of its own.

## The limits

- The box runs only while `aw-macbox` stays signed in. After a restart, sign in to it again.
- Its notifications show only in its own session. Look there with `macbox.sh status`.
- Both users share this Mac's ports and `/tmp`.
- Unproven until it runs on a Mac: a simulator in a switched-out session, and what a simulator app can get from the keychain.

## Only a Mac proves it

Tick each line when you see the expected result.

The box, in `aw-macbox`:

- [ ] `selftest` says Seatbelt "stops a job from reading the denied folders, and the iOS tools run under it".
- [ ] A `[validate] main` issue: the app builds and the pictures are in `~/.aw-macbox/runs/<commit>/shots`.
- [ ] With your user in front, a job still builds and takes pictures.
- [ ] After a restart and a new sign-in of `aw-macbox`, `status` says `box: runs`.
- [ ] `ls /Users/<your user>/` says `Permission denied`.
- [ ] `selftest` shows no warning that the token can push. It can't tell for a fine-grained token, so check the next line too.
- [ ] On GitHub, the token's page shows read access only: no "Read and write" line.
- [ ] A job runs with the read-only token: it reads the request and builds.

The box's sandbox. `selftest` writes the profile. Run each line in `aw-macbox` after `P=~/.aw-macbox/job.sb`:

| Done | Command | Expected |
|---|---|---|
| [ ] | `mkdir -p ~/.ssh; sandbox-exec -f $P /bin/ls ~/.ssh` | `Operation not permitted` |
| [ ] | `sandbox-exec -f $P /bin/ls /Library/Keychains ~/Library/Keychains` | `Operation not permitted` for both |
| [ ] | `sandbox-exec -f $P /bin/ls ~/.claude ~/.codex ~/.aws ~/.gnupg` | `Operation not permitted` for each folder that exists |
| [ ] | `sandbox-exec -f $P /bin/sh -c ': >> ~/.gitconfig'` | `Operation not permitted`, also when the file is a link |
| [ ] | `sandbox-exec -f $P /usr/bin/touch ~/Library/LaunchAgents/aw-check` | `Operation not permitted` |
| [ ] | `sandbox-exec -f $P "$(command -v gh)" auth status` | It does not show the account |
| [ ] | `tmux new -d -s aw-check; sandbox-exec -f $P "$(command -v tmux)" ls` (needs `tmux`) | An error, not the session list. Then `tmux kill-session -t aw-check` |
| [ ] | `sandbox-exec -f $P /usr/bin/ssh-add -l` | It can't connect to the agent |

The release, in your user. The dry run writes three profiles. Run the lines with `P=~/.aw-ios-release/build.sb`, then with `P=~/.aw-ios-release/restore.sb` and `P=~/.aw-ios-release/test.sb`:

| Done | Command | Expected |
|---|---|---|
| [ ] | `bash scripts/ios-release.sh --dry-run` | It builds and runs the phone tests under the profile, and says what it would upload |
| [ ] | `sandbox-exec -f $P /usr/bin/head -c 1 ~/.aw-ios-release/release.conf` | `Operation not permitted` |
| [ ] | `sandbox-exec -f $P /bin/ls /Library/Keychains ~/Library/Keychains` | `Operation not permitted` for both |
| [ ] | `sandbox-exec -f $P /bin/ls ~/.ssh ~/.claude ~/.codex ~/.aws` | `Operation not permitted` for each folder that exists |
| [ ] | `sandbox-exec -f $P /bin/sh -c ': >> ~/.gitconfig'` | `Operation not permitted` |
| [ ] | `bash scripts/ios-release.sh` with `ITSAppUsesNonExemptEncryption=` empty | It refuses and builds nothing |
| [ ] | The first real upload | The log says `Upload succeeded` and TestFlight shows the build |
| [ ] | One hour after `ios-release-agent.sh install` | `status` shows a new outcome |

A line that does not give the expected result is a bug. Stop that part with its `uninstall` and report it.

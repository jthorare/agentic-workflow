# TestFlight from your Mac

`scripts/ios-release.sh` publishes the newest commit of main to TestFlight, after it built it and ran the phone tests on your Mac. It asks no GitHub check, tag or comment. `scripts/ios-release-agent.sh` runs it every hour. Both run on your Mac only.

## See it first, with no key

```bash
bash scripts/ios-release.sh --dry-run
```

It shows every step, builds the app, runs the phone tests and stops before the upload. It needs no Apple account, never calls Apple and records no outcome. It still keeps its clone, the copy of the code, the packages and the logs in `~/.aw-ios-release`.

## One-time setup

First make the simulator build work: `bash scripts/ios-sim.sh` (`docs/ios/mac-box.md`). Then do these steps once:

1. Pay for the Apple Developer Program. TestFlight needs it.
2. Register the app's bundle id: developer.apple.com > Account > Identifiers.
3. Make the app: App Store Connect > Apps > + > New App, with that bundle id.
4. Add yourself as a tester: the app > TestFlight > Internal Testing > +. Keep automatic distribution on.
5. Make the key: App Store Connect > Users and Access > Integrations > App Store Connect API > Team Keys. The key downloads only once.
6. Put the key and the config in a folder only you can read:

```bash
mkdir -m 700 ~/.aw-ios-release
mv ~/Downloads/AuthKey_*.p8 ~/.aw-ios-release/AuthKey.p8
cp scripts/ios-release.conf.example ~/.aw-ios-release/release.conf
chmod 600 ~/.aw-ios-release/*
```

7. Fill in the four ids in `~/.aw-ios-release/release.conf`:

| Name | What it is | Where |
|---|---|---|
| `APPLE_TEAM_ID` | The id of your team, 10 characters | developer.apple.com > Account > Membership details |
| `ASC_KEY_ID` | The id of the key | Next to the key in Team Keys |
| `ASC_ISSUER_ID` | The id of your account for keys | Above the Team Keys table |
| `BUNDLE_ID` | The app's bundle id from step 2 | Identifiers |

8. Answer Apple's export compliance question yourself. Set `ITSAppUsesNonExemptEncryption` in `release.conf` to `true`, `false` or `ask`.
9. Publish once by hand: `bash scripts/ios-release.sh`.
10. Install the hourly run: `bash scripts/ios-release-agent.sh install`.

`AuthKey.p8` is the one real secret here. Anyone who has it can upload apps as your team. Never put it or `release.conf` in a repo, an issue or a chat. If it leaks, revoke it under Team Keys.

The signing happens with a certificate Apple keeps for the team ("cloud signing"), so the key needs the Admin role. This part is not proven yet.

## What one run does

1. It takes a lock. A second run at the same time does nothing.
2. It fetches main into its own clone. Your checkout is never touched.
3. It takes the newest commit of main. If that is the last published one, it stops: nothing to do. It never searches older commits for one that works. An old `release.conf` may still have `REQUIRED_CHECKS`; the line has no effect.
4. It stops if nothing the phone app ships changed since the last build. The list is the phone project, every project it refers to and the shared build files.
5. It takes the next build number from App Store Connect. The number is always above the last one used here.
6. It builds the app without signing it, under a Seatbelt profile. See "What can reach the key".
7. It runs the phone tests (`tests/Aw.Sindri.Ui.Phone.Tests`) from the same copy of the commit and without the key. Their profile is the build's, and it also keeps them from writing where the built app is. A failed test, or a run in which no test passed, uploads nothing.
8. It signs and uploads the app. Only Xcode's export gets the key. It counts as done only when Xcode's log says `Upload succeeded`. When Xcode fails after that line, the app is up, and no run uploads the commit again by itself. `status` says so until the next run, which then says that the commit may already be in TestFlight.
9. It writes down the commit. One commit is one build.

By default a build goes to testers of your own team only. `INTERNAL_ONLY=0` in `release.conf` changes that.

## The app's rights

Apple calls a right inside the signed app an entitlement. `scripts/ios-release.sh` holds the two lists a release may sign with:

| List | For | Rights | Named in |
|---|---|---|---|
| `RIGHTS` | The app | `aps-environment` = `production`, for notifications. The App Group `group.<BUNDLE_ID>`, the folder it shares with its widget | `Release.entitlements.template` |
| `WIDGET_RIGHTS` | The widget | The same App Group and nothing else: no keychain, no notifications | `SindriWidget.entitlements.template` |

The templates say `@BUNDLE_ID@`. A build fills in its own id, and the release fills in `BUNDLE_ID` from `release.conf`.

Turn the rights on at Apple **before the next release**. Without them the release stops at the local export and uploads nothing:

1. Open developer.apple.com > Account > Certificates, Identifiers & Profiles > Identifiers.
2. Click +, choose App Groups and register `group.<BUNDLE_ID>`.
3. Click the app's bundle id (`BUNDLE_ID` in `release.conf`).
4. Under Capabilities, tick Push Notifications and App Groups. Click Configure at App Groups and choose the group. Click Save, then Confirm.
5. Click +, choose App IDs and register `<BUNDLE_ID>.widget`, an explicit id.
6. Give that id App Groups with the same group. Don't tick Push Notifications.

Xcode makes the two profiles at the next release, one for the app and one for the widget.

The project names its rights in a `CodesignEntitlements` file for the phone build. Never call it `Entitlements.plist`: every build would sign with that file. For such an app a release does this:

1. It stops before the build unless each template holds exactly its list.
2. It checks the built widget. Its id must be `<BUNDLE_ID>.widget`, its version and build number the app's, and its kind a WidgetKit extension. Nothing else may be in `PlugIns` or inside the widget.
3. It signs the frameworks, then the widget, then the app, with the lists. The signature is a local one without a certificate. It never signs with the project's files.
4. It exports the app on your Mac, uploading nothing, and reads the rights of the app and of the widget. A missing or added right stops the release, and so does another app's id or team id.
5. It uploads.

### Two keys that end in .p8

Apple calls both of them an auth key. They don't replace each other.

| Key | Made in | Kept in | What it does |
|---|---|---|---|
| `AuthKey.p8` | App Store Connect > Users and Access > Integrations | `~/.aw-ios-release/` on the Mac that releases | Uploads builds |
| `key.p8` | developer.apple.com > Keys, with Apple Push Notifications service ticked | `$AW_SINDRI_HOME/apns/` on each computer that runs Sindri | Sends notifications ("Notifications to the phone" in `docs/sindri/remote.md`) |

## Every hour

| Command | What it does |
|---|---|
| `ios-release-agent.sh install --interval 7200` | Another time between runs, at least 300 seconds |
| `ios-release-agent.sh status` | The last outcome, the last build, failures in a row |
| `ios-release-agent.sh uninstall` | Stops it and removes the agent; your key and state stay |

The agent always runs main's copy of the release script, so a change to it needs no reinstall. That also means it trusts main: whoever can merge to main can change the script that uses your signing key. Install again only when a tool moved, such as `dotnet` or `node`. It does not run while you are logged out. A run the Mac slept through starts when it wakes.

## When it does not publish

- **A failure**, such as a build or a phone test that fails: nothing is uploaded, and `status` says why. The next hour takes whatever is newest then. After 3 failures of one commit it waits for a newer commit. `ios-release.sh --force` tries the same one again. No flag skips the phone tests.
- **A notification** comes once, after 3 failed runs in a row, whatever the commit. A publish, or a run with nothing to do, starts the count again. `status` shows it.
- **A full disk:** with less than `MIN_FREE_GB` (8) free it names the disk and builds nothing. This does not count against the commit.
- **An upload that was cut off:** the next run does not upload that commit again. Look in App Store Connect, then run `ios-release.sh --force` if the build is not there. An upload that Xcode reports as failed is tried again by itself, unless its log says `Upload succeeded`.
- **Disk use:** the copy of the code and the built app go away after every run, also a dry run. The logs and packages stay.
- **Logs:** `~/.aw-ios-release/logs/`, the last 10 runs. The team id, key id and issuer id are masked.
- **The app has the UI driver in it**: the release stops and says so. The driver is a debug tool that presses buttons in the app, so the project may refer to it in Debug builds only.
- **The app has an extension that isn't its widget, a watch app or an app clip**: the release stops and names it. It reads the rights of the app and of `PlugIns/SindriWidget.appex` only.
- **The app gets entitlements that are not on the list**: the release stops and names them. See "The app's rights".

## What can reach the key

The build and the phone tests run the code of main and the packages it uses. These things hold it back:

- The environment of the build and the tests has no key and no id.
- A Seatbelt profile denies it the signing folder, but for the copy of the code and a package cache of its own. It also denies your keychain and the other logins of your account, the same list the Mac box denies its jobs.
- The packages download first, under a second profile. It opens one macOS service more, `com.apple.SecurityServer`: .NET opens no TLS connection without it. The files of your keychain and of the System keychain stay denied. The build itself runs with that service closed.
- The release tries the profile first. It builds nothing when the build could still read the signing folder or list a keychain folder.
- Signing and uploading run outside the profile. Only Xcode's export gets the key.

**What this does not stop.** The profile limits accidents and is no barrier against hostile code: it allows what it does not name. The release script itself comes from main, so whoever can merge to main can use your key. The build also shares `~/.dotnet`, the folders on your `PATH` and your shell's files with everything else in your account. With one macOS account for the Mac box and the release, the key is only as safe as every pull request the box has run. Use a separate account for the box ([first-run.md](first-run.md)). `ios-release-agent.sh install` refuses in an account that runs the box, unless `release.conf` has `LET_PR_APPS_READ_MY_RELEASE_KEY=1`.

Only a Mac can show that the build works under this profile, and that Seatbelt keeps each rule.

## The encryption question

Apple asks whether the app uses encryption that is not exempt from US export rules. The app uses ssh, and the answer is a legal statement about your app, so only you give it. Apple's page "Complying with Encryption Export Regulations" says what counts as exempt.

Set `ITSAppUsesNonExemptEncryption` in `release.conf`: `false` for no or only exempt encryption, `true` otherwise. Apple refuses an upload with `true` when it holds no encryption documents for the app. With `ask` the app gives no answer: App Store Connect asks you its questions about each build, and testers get the build after you answer. While it is empty, nothing is built or uploaded, and no flag skips this. The release writes your answer into the app's `Info.plist`. If the project's own `Info.plist` gives a different answer, the release stops.

## Not proven yet

The test suite uses stand-ins for Xcode, launchd and App Store Connect. Only your Mac and your Apple account can prove these:

- The real build for a phone, and the phone tests under the profile.
- The signing of an unsigned archive at the upload, with cloud signing.
- That Apple takes the upload and TestFlight shows it.
- That Xcode makes both profiles with the App Group, and that TestFlight shows the widget.
- That Apple's export keeps the rights of a local signature, and what else it adds to them. Try it with a local export before the project names a right.
- The hourly agent on a real Mac.

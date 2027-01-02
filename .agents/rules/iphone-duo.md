---
description: The phone app (iPhone Duo only) — its two screens, sizes to test, proof
globs:
  - "src/Sindri/Aw.Sindri.Ui.Phone/**"
  - "src/Sindri/Aw.Sindri.Ui.iOS.Host/**"
  - "tests/Aw.Sindri.Ui.Phone.Tests/**"
  - "scripts/ios-sim.sh"
  - "scripts/mac/**"
  - "docs/ios/**"
paths:
  - "src/Sindri/Aw.Sindri.Ui.Phone/**"
  - "src/Sindri/Aw.Sindri.Ui.iOS.Host/**"
  - "tests/Aw.Sindri.Ui.Phone.Tests/**"
  - "scripts/ios-sim.sh"
  - "scripts/mac/**"
  - "docs/ios/**"
alwaysApply: false
---

# iPhone Duo

The owner has one phone, an iPhone Duo. Design, test and prove the phone app on it. Do no work for another iPhone.

## The two screens

Read from the iPhone Duo simulator, iOS 27.1, Xcode 27.1, scale 3:

| Pose | Points, width x height | Left for the app |
|------|------------------------|------------------|
| Closed (outer screen) | 466 x 678 | 381 wide |
| Open, held wide (inner screen) | 951 x 669 | 866 wide |
| Open, held upright | 669 x 951 | not measured |

- The time and the battery are a column on the **right**, about 85 points wide. There is no status bar across the top. The left and right insets differ, so never copy one to the other.
- Both screens are short: 678 and 669 points. The keyboard takes about 40% of either one. Keep the main button reachable with the keyboard open.
- The phone has Touch ID and no Face ID. Ask iOS for the name (`OwnerCheck`). Never write "Face ID" in a screen.

## Layout

- Choose the layout from the width the view has now, not from the device or its orientation. Opening the phone resizes the running app.
- 700 points or wider: a tab with a list shows the list and the chosen item side by side. Narrower: the list opens the item on its own page.
- Opening or closing the phone keeps the tab, the chosen item, the scroll position and typed text.
- A form or a page of buttons gets the class `column` in `PhoneView.axaml`, which stops it at 600 points. A list, a board or a terminal takes the whole width.
- `PhoneView.Fit` is the only place that keeps clear of the safe area. `TopLevel.AutoSafeAreaPadding` stays off: with both, the right column was taken off twice and the closed phone lost 85 points.

When a tab reads, and for how long: `docs/ios/tab-reads.md`.

## Tests

`ScreenTests` draws every fixture closed, open and upright, at normal and at 1.5x text. Add each new screen to `PhoneFixtures`: the tests and the Mac's screenshots both read that list. A headless test has no safe area, so only a simulator can prove the insets.

## Proof

A PR that changes a phone screen shows it closed and open on the iPhone Duo simulator, from a Mac. A builder on Linux writes "not seen on the Duo" and the fixture names in the PR, and the Mac session adds the pictures.

- The Duo has two displays. `xcrun simctl io <udid> enumerate` lists them; pass the lit one to `screenshot --display=<port uuid>`. Without it, simctl shoots the inner screen, which is black when the phone is closed.
- `ui-evidence ios-run docs/sindri/ui-evidence/ios-screens.json <run-dir>` shoots every screen in its manifest closed and open and fails on a layout or pixel regression (`docs/csharp/evidence-ios.md`). Add each new screen to that manifest: a tab's main screen with all four `looks`, one with a text box also with `keyboard` and `fold`.
- `simctl` can't fold the phone. `scripts/ios-capture.sh` does it with a UI test; by hand, use the fold and unfold buttons of Device Hub.
- A `fold` entry opens and closes the phone with the app running and a draft typed. For a changed screen without one, do that by hand.

## Building

- The iOS workload must match the Xcode. Xcode 27.1 needs `dotnet workload install ios --version 10.0.403`. Without the version, .NET installs the newest workload, which refuses an older Xcode.
- Build with the iOS 27.1 SDK or newer: an app from an older SDK doesn't get the whole screen.
- Linux only type-checks the iPhone project. The analyzers and the linker run on the Mac, so expect new errors there.

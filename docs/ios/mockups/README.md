# Phone mockups

The owner approved these mockups. They are dark only and hold sample data. Open `index.html` in a browser. It loads nothing from outside and runs no script. Each screen is 390 x 844 points. For the Duo's poses, see `.agents/rules/iphone-duo.md`.

## Screen names

The number above a screen in the mockups leads to the name that `bash scripts/ios-sim.sh --screen <name>` takes.

| Mockup | Screen name |
|---|---|
| 1, 1b | `1-computers`, `1b-computers-empty` |
| 2, 2 (revised) | `2-add-computer`, `2r-add-computer-pasted` |
| 2b, 3, 4 | `2b-use-a-key`, `3-fingerprint`, `4-connecting` |
| 4b, 4c | `4b-home-reconnecting`, `4c-home-lost` |
| 5.1, 5.2 | `5.1-wrong-password`, `5.2-refused` |
| 5.3 (both) | `5.3-unreachable` |
| 5.4, 5.5 | `5.4-not-installed`, `5.5-not-running` |
| 5.6, 5.7, 5.8 | `5.6-fingerprint-changed`, `5.7-access-ended`, `5.8-key-gone` |
| 5.9, 5.10 | `5.9-keys-only`, `5.10-key-refused` |
| 5.11, 5.12 | `5.11-another-install`, `5.12-no-tunnels` |
| 5.13, 5.14 | `5.13-local-network`, `5.14-remote-off` |
| 6, 7, 8 | `6-home`, `7-needs-you`, `8-live-wall` |
| 10, 11 | `10-usage`, `11-remove` |
| E1, E2 | `E1-boards-empty`, `E2-needs-you-empty` |
| L1 | `L1-locked` |

Screen 9 (Mate) and screen E3 (Live Wall with no session) have no screen name yet. Some screen names have no mockup. The full list is in `src/Sindri/Aw.Sindri.Ui.iOS.Host/Fixtures/PhoneFixtures.cs`.

## Tabs

The approved order is Boards, Needs You, Live Wall, Mate, Usage. The mockups label the last tab "Quota", and the app calls it "Usage" on purpose, so that is not a bug. The app on `main` has another tab order and no Mate tab yet. The team knows, so don't report it.

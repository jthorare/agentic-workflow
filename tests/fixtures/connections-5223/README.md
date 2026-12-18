# Connections on macOS (#5223)

| Fixture | 1728 x 900 | 1000 x 900 |
|---|---|---|
| GitHub and Linear connected, Slack offers Add token | [Wide](connections-1728.png) | [Narrow](connections-1000.png) |
| Long GitHub account and two Slack accounts, Linear offers Add token | [Wide](connections-multiple-1728.png) | [Narrow](connections-multiple-1000.png) |

Google and Spotify offer browser sign-in in both fixtures.

## Native capture

Run this from the checkout root in a macOS GUI session with the repo's .NET SDK.
Use the shared QA lock when running alongside other jobs.

```bash
bash tests/fixtures/connections-5223/capture.sh
```

The script builds [the harness](Program.cs.txt) in a new temporary directory and prints its path.
It uses the desktop backend and in-memory ports with synthetic accounts. Before saving each frame,
it checks all five states, smaller subdued captions, text bounds and the header against the first card.
It also checks both Slack account names in the second fixture.

The PNGs show the native dark `ShellWindow` client area rendered at 96 DPI.
The harness checks the `NSWindow` handle and client size before calling `RenderTargetBitmap.Render(window)`.
The script compares the new PNGs with [the original hashes](SHA256SUMS). Rendering can vary with the OS or fonts.

## Verification

The harness at `ca5d0e37aa` captured all four frames on macOS 27.2.1 arm64 with .NET 10.0.14 and Avalonia 12.1.4.
The first pair matched the previous PNGs byte for byte. All four passed the native checks.

At 1728 px, the actions align across all five cards. At 1000 px, Google and Spotify wrap onto a second line.
In each frame the heading starts at the first card's left edge, and Custom connection stays beside the count.
The long name wraps onto two lines. Both Slack names and Rename buttons fit.
Visual inspection found no clipped controls or overlapping text.

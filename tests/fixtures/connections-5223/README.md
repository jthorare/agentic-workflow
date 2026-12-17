# Connections on macOS (#5223)

At [1728 x 900](connections-1728.png), all five cards share one action line. At [1000 x 900](connections-1000.png), Google and Spotify wrap together onto a second line.
In both frames, Custom connection sits beside the count. Replace token aligns with Add token, with "Not used yet" above them.
Both overflow buttons remain visible. Visual inspection found no clipped controls or overlapping text.

## Native capture

Run this from the checkout root in a macOS GUI session with the repo's .NET SDK.
Use the shared QA lock when running alongside other jobs.

```bash
bash tests/fixtures/connections-5223/capture.sh
```

The script builds [the harness](Program.cs.txt) in a new temporary directory and prints its path.
It uses the desktop backend and in-memory ports. It seeds GitHub and Linear with synthetic work accounts.
Slack offers Add token. Google and Spotify offer browser sign-in. The harness checks all five states,
smaller subdued captions and text bounds before saving each frame.

The PNGs show the native dark `ShellWindow` client area rendered at 96 DPI.
The harness checks the `NSWindow` handle and client size before calling `RenderTargetBitmap.Render(window)`.
The script compares the new PNGs with [the original hashes](SHA256SUMS). Rendering can vary with the OS or fonts.

## Verification

The committed harness at `30341ba221` reproduced both PNGs byte for byte on macOS 27.2.1 arm64
with .NET 10.0.14 and Avalonia 12.1.4. Both native captures passed the state, metadata and overlap checks.

# Agents on macOS · issue 2811

The captures use product commit `7803bf1b4331aadab0778611391caa7a1ac18ab1`, UI tree `897f45811d36fdeb3e338e458bd9270523b365c6`. The evidence commit changes no product or test files. Check the tree with `git rev-parse HEAD:src/Sindri/Aw.Sindri.Ui` and the images with `shasum -a 256 -c SHA256SUMS` from this directory.

A temporary project referenced the desktop app and test fixtures. It opened ShellWindow on macOS with a synthetic API, fake clipboard, isolated home and dark theme. RenderTargetBitmap rendered the window at 96 dpi. These are client-area frames in logical pixels from a live NSWindow at 2× scale. No screen recording or personal session data was used.

| State | 1000 × 960 | 1728 × 960 |
|---|---|---|
| missing | [1000](missing-1000.png) | [1728](missing-1728.png) |
| mixed | [1000](mixed-1000.png) | [1728](mixed-1728.png) |
| running | [1000](running-1000.png) | [1728](running-1728.png) |
| running-details | [1000](running-details-1000.png) | [1728](running-details-1728.png) |
| missing folder | [1000](running-open-error-1000.png) | [1728](running-open-error-1728.png) |
| idle | [1000](idle-1000.png) | [1728](idle-1728.png) |
| idle-details | [1000](idle-details-1000.png) | [1728](idle-details-1728.png) |
| unknown | [1000](unknown-1000.png) | [1728](unknown-1728.png) |
| unknown-details | [1000](unknown-details-1000.png) | [1728](unknown-details-1728.png) |

The ticket defines these states. The workflow mockup uses different rows and sizes. There is no matching pixel baseline. The API exposes no Git branch and every production host returns Focus pending. Copy uses a fake clipboard. Open targets a missing synthetic directory, so the check covers failure feedback and reopening the same session. It does not launch Finder on a real repo.

The prior judge outcome remains partial (decision `66499e3f-ee67-4d88-bec8-d9d54287d103`).

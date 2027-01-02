# Reviews when GitHub fails to refresh (#5224)

We compared the Dec 16 private screenshot with synthetic dark-mode captures at both widths. The screenshot showed the outage in the subtitle and the Retry row, an all-clear with two hints, and orange Library text competing with Retry. Only synthetic frames appear below.

## Native macOS desktop comparison

We opened the fixed Reviews page in a native macOS 27.2.1 (26B131) arm64 window with the synthetic fixture below. The temporary capture app used Avalonia's `UsePlatformDetect`, Inter and the production `ShellWindow`. It verified the `NSWindow` handle, effective `Dark` theme and both client sizes. At display scale 2, `RenderTargetBitmap.Render(window)` captured just the app's client area at 96 dpi.

We compared both native captures with the Dec 16 reference. The outage disappeared from the subtitle, leaving the login. One GitHub warning gives the last read with Retry beside it. The all-clear and two hints became one unverified message. The Library error retains its own icon and uses quieter text. Neither width showed clipped controls or overlapping text.

Bounds below use client coordinates in logical pixels, ordered x, y, width, height.

| Native window | Library | Retry | Unverified panel |
|---|---|---|---|
| 1728 × 900 | 1452.5, 72, 251.5, 31 | 288, 138, 51, 29 | 24, 183, 1680, 88 |
| 1000 × 900 | 724.5, 72, 251.5, 31 | 288, 138, 51, 29 | 24, 183, 952, 88 |

![Native dark Reviews window at 1728 px](reviews-macos-1728.png)

![Native dark Reviews window at 1000 px](reviews-macos-1000.png)

## Reviews display contract

The API reports the cached list and its freshness independently. An empty cache can coexist with a failed refresh. Only a successful GitHub read verifies that no PRs need attention. `ReviewsPageViewModel.ShowReadState` makes this decision once for the subtitle, warning and empty panel on initial load and Retry. This also covers older servers that send `freshness`, `stale` and `empty` together. A failed request clears the previous all-clear and leaves one Retry.

The [shared UI issue (#3325)](https://github.com/jthorare/agentic-workflow/issues/3325) covers failed reads and empty states on each page. This Reviews fix preserves the existing API contract.

## Synthetic regression frames

We captured the regression frames on macOS 27.2.1 (26B131), arm64, with Avalonia Headless and the Skia renderer (`AW_UI_FRAMES=1`). The fixture combines an empty cache, a failed GitHub refresh and an unreadable Library folder. `ReviewsRefreshLayoutTests` checks the window's effective dark theme and reports the OS and architecture for each width.

### 1728 × 900

The synthetic baseline reproduces the screenshot's duplicate outage and false all-clear. After the fix, the subtitle shows only the login. One warning shows the last read at 23:45 and Retry. A single line says the list could not be verified. The separate Library button retains its warning icon with quieter text. No controls clip or overlap.

![Before at 1728 px](before/ph7-reviews-unverified-1728.png)

![After at 1728 px](ph7-reviews-unverified-1728.png)

### 1000 × 900

At the narrower width, the same outage and two hints from the screenshot appear in the baseline. After the fix, Retry still fits beside the single timestamped warning. The Library button stays in the top right, clear of the login subtitle. The unverified message fits on one line. No text overlaps and neither control clips.

![Before at 1000 px](before/ph7-reviews-unverified-1000.png)

![After at 1000 px](ph7-reviews-unverified-1000.png)

## Synthetic capture hashes

Run `shasum -a 256 before/*.png *.png` in this directory to compare the six PNGs.

```text
52cd1a6f2a5b5b9ecdb41bcc9bc1e400c7e284451c4c7c4e0c4579e06e1a5644  before/ph7-reviews-unverified-1000.png
dd481cb570a9f348327c93158319252924f5471ca215d52d22ecb6364bfe77c0  before/ph7-reviews-unverified-1728.png
3ce097281fa65c70088c2997c73a45f2ce5fa9993b85433e6a3ff2cff75aef05  ph7-reviews-unverified-1000.png
22004a99831eaf510265f257dc8ab28920582a66b48aba4aeeb3fd332853b40f  ph7-reviews-unverified-1728.png
0f3150403976881b1e17510805ccb0be6c8e8ca7f28732b5249e44f9f8f97f6e  reviews-macos-1000.png
9efbd5644d91c57558b0346fdaf072d613219df0868bf9e1672bce13c1072156  reviews-macos-1728.png
```

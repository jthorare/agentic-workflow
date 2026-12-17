# Work → Linear · December 16 layout comparison

The December 16 report showed keys below even short titles, with wide gaps before the state transition and again before the time.
At both widths, APP-1 now fits on one line. Its timestamp follows the transition by 16 px.
APP-2 wraps onto two complete lines as the title column narrows from 568 to 422.5 px.

APP-3 has no transition. ENG-12 shows optional priority and project badges after the time.
No text overlaps. All actions fit. Part of the next row appears at the bottom of the list.

## Native macOS capture

A temporary harness opened Sindri's ShellWindow with Avalonia UsePlatformDetect on macOS 27.2.1 (26B131, arm64).
Avalonia reported `NSWindow` for `HandleDescriptor`, a scale of 2× and the Dark theme.
The harness supplied FakeSindriApi with the synthetic LinearUpdateLayoutTests fixture and rendered only the window's client area with RenderTargetBitmap at 96 dpi.
The UI binaries came from feb095ce50. Their source and the fixture match 97a4f00ac2, which changes only LinearUpdateScrollTests.

At both sizes the native window showed 320 assigned rows. APP-1 measured 20 px high and APP-2 measured 40 px.
The text layout reported one and two lines respectively with no collapsed lines. Each title's box matched its text height.

## Scope while scrolling

The harness scrolled the expanded group to offsets 0, 2852, 5704, 8556 and 11408 px at both sizes.
It checked that the card heading, group header, scope label and action stayed inside the window at each offset.
“Assigned to you” counts 320 issues. “All groups · 361 items” sits 12 px from “Mark all seen” above that group.
The end frames show APP-320 with both counts and the action still visible.
Separate tests cover Tab, focus on row 200, wheel input and clearing both groups.

### 1728 × 960

![Wide dark Linear view at the first assigned issue](linear-updates-1728.png)

![Wide dark Linear view at the last assigned issue](linear-updates-1728-end.png)

### 1000 × 960

![Narrow dark Linear view at the first assigned issue](linear-updates-1000.png)

![Narrow dark Linear view at the last assigned issue](linear-updates-1000-end.png)

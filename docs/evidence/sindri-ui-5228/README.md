# Work → Linear · December 16 layout comparison

The December 16 report showed keys below even short titles, with wide gaps before the state transition and again before the time.
In both frames below, APP-1 fits on one line. Its timestamp follows the transition by 16 px.
APP-2 wraps onto two complete lines at different points as the title column narrows.
APP-3 has no transition. ENG-12 shows optional priority and project badges after the time.
The controls fit without overlapping text at both widths. The viewport edge shows part of the next scrollable row.

## Scope while scrolling

“Assigned to you” counts 320 issues. “All groups · 361 items” appears 12 px from “Mark all seen” in the card header above that group.
At 0%, 25%, 50%, 75% and 100% of the group's scroll range, LinearUpdateScrollTests checks the header positions, counts and action label.
At the last row it activates the button and verifies that both groups clear. LinearUpdateLayoutTests checks Tab and focus on row 200.

## Capture

Captured on macOS 27.2.1 (26B131, arm64) from the Sindri Avalonia shell in dark mode at f858e67a9f.
LinearUpdateLayoutTests used synthetic API responses and the headless Skia renderer with AW_UI_FRAMES=1.
Both test classes passed at both sizes. These images contain only fixture data.

### 1728 × 960

![Wide dark Linear view with 320 assigned issues and the all-groups action](linear-updates-1728.png)

### 1000 × 960

![Narrow dark Linear view with the long title wrapping before the transition](linear-updates-1000.png)

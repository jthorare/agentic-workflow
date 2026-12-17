# Workflows list in dark mode (#5227)

`WorkflowsListBoundsFramesTests` rendered these synthetic fixtures with Avalonia Headless on macOS arm64 and `AW_UI_FRAMES=1`. Visual inspection of all four frames found aligned headings, no clipped controls and no overlapping text. Each icon sits in the same 24 px gutter reserved by the header. The name starts 16 px after that gutter. The tests measure both positions.

## Eight manual workflows

Six workflows show **Never run**. The other two show their latest result from recent history. At 1728 px, **Not scheduled** explains the absence of a next run. At 1000 px, the list moves **Not scheduled** into Trigger beside **By hand**.

![Manual workflows at 1728 × 900](wf-bounds-manual-1728.png)

![Manual workflows at 1000 × 900](wf-bounds-manual-1000.png)

## Active scheduled workflow alongside manual workflows

Check build shows **Every day**, **Failed 3m ago** and **Active** at both widths. Both frames show 12:30, under Next run at 1728 px and beside Every day at 1000 px.

![Scheduled and manual workflows at 1728 × 900](wf-bounds-mixed-1728.png)

![Scheduled and manual workflows at 1000 × 900](wf-bounds-mixed-1000.png)

## Visual review on macOS 27.2.1 Arm64

The test asserts the window’s actual theme is Dark. It checks the window and clipping ancestors of each visible control with positive dimensions under WorkflowsRoot. It compares sibling rectangles separately from nested controls and ignores empty text for overlap. Each linked record comes from the test and includes a SHA-256 digest of the rendered PNG. These are Skia renders from Avalonia Headless, without native window chrome.

| Fixture and capture record | Controls checked | Visual inspection |
|---|---:|---|
| [Manual 1728](wf-bounds-manual-1728.png.txt) | 239 | Name aligns after the icon gutter. All eight Not scheduled labels fit between the result and history. |
| [Manual 1000](wf-bounds-manual-1000.png.txt) | 238 | Not scheduled fits beside By hand in all eight rows. The six Never run labels align with Last run. State stays inside the right edge. |
| [Mixed 1728](wf-bounds-mixed-1728.png.txt) | 239 | The failed daily workflow shows 12:30 under Next run. Its red bar and green Active label occupy separate columns. |
| [Mixed 1000](wf-bounds-mixed-1000.png.txt) | 238 | 12:30 fits between Every day and Failed 3m ago. The group hint clears the right edge. |

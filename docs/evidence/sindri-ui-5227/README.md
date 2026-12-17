# Workflows list in dark mode (#5227)

`WorkflowsListBoundsFramesTests` rendered these synthetic fixtures with Avalonia Headless on macOS arm64 and `AW_UI_FRAMES=1`. Visual inspection of all four frames found aligned headings, no clipped controls and no overlapping text. The tests also check text and control bounds.

## Eight manual workflows

Six workflows show **Never run**. The other two show their latest result from recent history. At 1728 px, **Not scheduled** explains the absence of a next run. At 1000 px, the list hides the entire Next run column.

![Manual workflows at 1728 × 900](wf-bounds-manual-1728.png)

![Manual workflows at 1000 × 900](wf-bounds-manual-1000.png)

## Active scheduled workflow alongside manual workflows

Check build shows **Every day**, **Failed 3m ago** and **Active** at both widths. The wider frame also shows the next run at 12:30.

![Scheduled and manual workflows at 1728 × 900](wf-bounds-mixed-1728.png)

![Scheduled and manual workflows at 1000 × 900](wf-bounds-mixed-1000.png)

## Visual review on macOS 27.2.1 Arm64

The test asserts the window’s actual theme is Dark. It checks the window and clipping ancestors of each visible control with positive dimensions under WorkflowsRoot. It compares sibling rectangles separately from nested controls and ignores empty text for overlap. Each linked record comes from the test and includes a SHA-256 digest of the rendered PNG. These are Skia renders from Avalonia Headless, without native window chrome.

| Fixture and capture record | Controls checked | Visual inspection |
|---|---:|---|
| [Manual 1728](wf-bounds-manual-1728.png.txt) | 231 | Name aligns after the icon gutter. All eight Not scheduled labels fit between the result and history. |
| [Manual 1000](wf-bounds-manual-1000.png.txt) | 222 | Both result chips fit. The six Never run labels align with Last run. State stays inside the right edge. |
| [Mixed 1728](wf-bounds-mixed-1728.png.txt) | 231 | The failed daily workflow shows 12:30 under Next run. Its red bar and green Active label occupy separate columns. |
| [Mixed 1000](wf-bounds-mixed-1000.png.txt) | 222 | Every day and Failed 3m ago remain legible after Next run collapses. The group hint clears the right edge. |

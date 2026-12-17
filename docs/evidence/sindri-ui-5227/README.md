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

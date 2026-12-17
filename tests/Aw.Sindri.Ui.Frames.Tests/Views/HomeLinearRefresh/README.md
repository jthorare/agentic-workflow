# Quiet Home on macOS in dark mode

[HomeLinearRefreshTests](../HomeLinearRefreshTests.cs) rendered these Avalonia headless frames on macOS with synthetic data and `AW_UI_FRAMES=1`. Keep this case for the [ranked inbox](https://github.com/jthorare/agentic-workflow/issues/3733).

Both widths show the assignment error, Retry and the cached count on one line without clipping or overlapping text. Reviews shows two waiting PRs once in the Todo footer. Empty Needs you and Running each take 66 px. The setup action and one queued item fit without scrolling.

Retry restores three assigned issues at both widths. The count stays at 361 distinct issues with changes across 362 cached events.

## 1000 × 900

The cached count ends near x=805, inside the card's right edge at x=976. Search collapses to its icon.

![Home at 1000 px with an assignment error and cached changes](macos-dark-1000.png)

## 1728 × 900

The wider window keeps the same order, expands Search and gives the queue more room. The queued card starts at y=382 in both frames.

![Home at 1728 px with an assignment error and cached changes](macos-dark-1728.png)

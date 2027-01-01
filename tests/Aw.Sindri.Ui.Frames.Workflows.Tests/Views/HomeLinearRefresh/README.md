# Quiet Home on macOS in dark mode

[HomeLinearRefreshTests](../HomeLinearRefreshTests.cs) rendered these Avalonia headless frames on macOS with synthetic data and `AW_UI_FRAMES=1`. Keep this case for the [ranked inbox](https://github.com/jthorare/agentic-workflow/issues/3733).

Both widths show the assignment error, Retry and the cached count on one line without clipping or overlapping text. Reviews shows two waiting PRs once in the Todo footer. Empty Needs you and Running now put the status beside the heading on one 36 px row. The setup action and one queued item fit without scrolling.

Retry restores three assigned issues at both widths. The count stays at 361 distinct issues with changes across 362 cached events.

## 1000 × 900

The cached count ends near x=805, inside the card's right edge at x=976. Search collapses to its icon.

![Home at 1000 px with an assignment error and cached changes](macos-dark-1000.png)

## 1728 × 900

The wider window keeps the same order, expands Search and gives the queue more room. At both widths the queued card starts at y=352 and ends at y=420. The setup action remains in the top 168 px.

![Home at 1728 px with an assignment error and cached changes](macos-dark-1728.png)

## Regression results

On macOS arm64, the shared QA run at `80090f4386` passed all 15 tests with zero failures or skips. Both mixed-state PNGs matched the files above byte for byte.

| Test class | Passed | What it checks |
| --- | ---: | --- |
| HomeLinearRefreshTests | 2 | Failed assignments, 361 changed issues and successful Retry at both widths |
| [HomeLinearLayoutTests](../HomeLinearLayoutTests.cs) | 4 | Same-row spacing, upper-half visibility, Decisions filter and ranked inbox at both widths |
| NeedsYouEmptyLayoutTests | 2 | Left alignment and 24 px inset in the status cell |
| FromElsewhereLineTests | 7 | Footer links, names, empty state and keyboard actions |

The ranked inbox test switches to Home as rows while assignments fail. All six ranked rows render independently. Switching back restores the error and Retry. Retry then loads three assignments and keeps the cached count at 361.

Run from the repository root with the shared QA lock function loaded.

```bash
export AW_UI_FRAMES=1
locked dotnet test --project tests/Aw.Sindri.Ui.Frames.Workflows.Tests/Aw.Sindri.Ui.Frames.Workflows.Tests.csproj \
  --filter-class Aw.Sindri.Ui.Frames.Workflows.Tests.Views.HomeLinearRefreshTests \
  --filter-class Aw.Sindri.Ui.Frames.Workflows.Tests.Views.HomeLinearLayoutTests \
  --filter-class Aw.Sindri.Ui.Frames.Workflows.Tests.Views.FromElsewhereLineTests \
  --filter-class Aw.Sindri.Ui.Frames.Workflows.Tests.Views.NeedsYouEmptyLayoutTests
```

# Context Map · concept columns

[ConceptColumnsFramesTests](../../Views/ConceptColumnsFramesTests.cs) renders the Context page in dark mode on macOS with synthetic data. With `AW_UI_FRAMES=1`, `Frame(window, …)` saves each rendered window before the test focuses the long name. The test compares column positions before and after keyboard focus and checks that the empty pin contains its explanation and button without overlap.

## 1728 × 900

The 24-page and one-page labels used to start at x=1474 and x=1509. Both now start at x=1314, directly below “Pages in no concept (8)”. File counts start at x=1490 even on the two rows without suggestions. Edit pin fits inside Refunds, clear of its explanation. New pin and Add several are fully visible.

![Dark Context Map with aligned counts at 1728 pixels](context-concept-columns-1728.png)

## 1000 × 900

The same labels moved from x=746 and x=781 to a shared x=586. File counts start at x=762. The long name ends before the one-page label. The link, pin buttons and explanation remain fully visible. Visual inspection found no clipped controls or overlapping text at either width.

![Dark Context Map with aligned counts at 1000 pixels](context-concept-columns-1000.png)

## Pixel measurements

The table gives inclusive horizontal ranges of visible lettering in the two PNGs, measured from the left edge using green channel values of 80 or more.

| Label | 1000 px | 1728 px |
| --- | --- | --- |
| New pin / Add several | 818–866 / 894–965 | 1546–1594 / 1622–1693 |
| Long name / one suggestion | 38–493 / 586–708 | 38–493 / 1314–1436 |
| 24 suggestions / 125 files | 587–723 / 763–805 | 1315–1451 / 1491–1533 |
| No files yet / Edit pin | 763–820 / 914–957 | 1491–1548 / 1642–1685 |

The narrow frame leaves 92 pixels between the long name and its suggestion. Both frames leave 39 pixels between the longest suggestion and its file count.

[ConceptBoundsFramesTests](../../Views/ConceptBoundsFramesTests.cs) checks the header and all rows at both widths before focus and after each row gets keyboard focus. It checks rendered text dimensions, collapsed lines, control bounds and overlap. Each focus step verifies the pin action is visible and compares all four file positions with their original column.

## Frame verification and resizing

At `efa0d7c624`, both fresh renders from the frozen test matched these PNGs byte for byte. The separate bounds test passed both widths with all four file counts aligned through focus changes. It also focuses Refunds and resizes the same window in each direction, checking that the explanation and Edit pin stay visible inside the row without intersecting.

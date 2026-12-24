# Projects blocked PR counts (#5226)

`ProjectsBlockedFramesTests` rendered these dark-mode windows on macOS 27.2.1 (arm64). These PNGs show the actual Avalonia views rendered by Headless with Skia and `AW_UI_FRAMES=1`. The test captures the rendered window directly, without a native desktop screenshot. The synthetic **My work** fixture groups two at-risk projects and ten projects without open PRs by Health.

| Window | Before | After |
| --- | --- | --- |
| 1728 × 1000 | ![Long reasons follow each name](before/projects-blocked-1728.png) | ![Blocked counts align with PR totals](after/projects-blocked-1728.png) |
| 1000 × 1000 | ![Long names crowd out health dots](before/projects-blocked-1000.png) | ![Both dots and overdue targets remain visible](after/projects-blocked-1000.png) |

At 1728 px, the full reasons used to start at different positions. At 1000 px, both health dots disappeared. Both widths now show 2 blocked and 1 blocked beside the respective totals of 6. Click a count or press Enter on it for the breakdown.

The names share a left edge. The narrower window shortens long names with an ellipsis. The reviewer, overdue date and controls fit without overlap. All ten rows under **No open PRs** have empty PR cells.

Older servers may omit the distinct blocked count. At-risk and off-track rows then show the open PR total and a **Blockers** button. One PR may have several blockers, so adding the causes would overcount.

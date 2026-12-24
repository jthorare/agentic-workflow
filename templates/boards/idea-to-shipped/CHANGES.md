# Changes

## 1

The first version of the shared board.

- Stages for a card: design, build, review, checks, merge.
- A second path for bug cards, paused until you turn it on.
- Four workflows that start from pull request events. The conflict one and the review comment one are paused.
- Each event workflow reads the first line of the pull request before it does anything.
- Drafts: after the code review, a fresh helper uses the real app when the change has a screen.
- Done: the newest base is merged in and built before a merge.
- A bug fix that is partly proven or not proven says so.

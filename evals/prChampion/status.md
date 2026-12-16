fire_rate: not run
delta: not run
last_run: never
pr: #4925

New skill (issue #4925). No real run yet: a real run needs the lane lead's spend line.
- prChampion-forced: one readonly pass on a PR whose Buildkite check is pending and whose bot review is on the commit before head.
  It checks the HEAD gates, not the fixers.

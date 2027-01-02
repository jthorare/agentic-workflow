models: scripts/ci/quarantine.mjs scripts/ci/quarantine-publish.mjs .github/workflows/quarantine.yml
# FlakyQuarantine

- **Models:** the flaky-test quarantine. Main runs every test and keeps the reports. An evaluation reads main's `.github/quarantine.json` and the reports, then proposes a new list as the pull request `ci/quarantine-sync`. Somebody merges it. Pull requests skip the tests the list names.
  - Actors: main's test runs (each test passes or flakes at any time), the evaluation, the owner who merges, a person whose own pull request takes an entry out, the GitHub API that fails and comes back, and time.
  - One test stands for `Aw.Redaction`, `Sandbox` and the other names in `DENYLIST`. It can flake like any other.
- **Invariants:**
  - `NeverSkipsDenied`: no security test is ever in the list or in the pull request.
  - `CapHolds`: neither holds more entries than the cap.
  - `TypeOK` is the shape.
- **Properties:**
  - `ErrorChangesNothing`: an evaluation that can't read GitHub proposes nothing.
  - `EntersOnlyOnEvidence`: a test enters with 2 flaky failures in the window and without its green streak.
  - `GreenLeaves`: a test that stays green leaves main's list.
  - `SkipEnds`: every skip ends by itself. An entry is renewed only after its end, so a test that stays flaky runs on pull requests in between.
  - `NotFlakyStopsSkipping`: a test that is no longer flaky stays out of the skips.
- **Fairness:** weak fairness on time and on GitHub coming back, strong fairness on the evaluation and the merge. `NoMerge.cfg` drops all but time: `SkipEnds` and `NotFlakyStopsSkipping` hold when nobody ever merges. No fairness on a failure, a pass or a person's removal.
- **Bounds:** 2 tests that may be listed and 1 security test for safety, 1 of each for liveness. 1 place, a life of 2 ticks, 2 green runs.
- **Witnesses:** three designs that must fail. `NoGuardSkipsDenied` has no guard on other pull requests, `ErrorReadAsEmpty` reads an API error as no reports, and `FilterIgnoresTtl` waits for a merge to end a skip. The `Never*` ones are reachability checks.
- **Not modelled:** the issues (they follow the list and decide nothing), how a flaky failure is told from a broken test, and a git merge that combines two lists line by line. A person can only take entries out, so a combined list is never longer than the proposed one.
- **Run:** `scripts/tlc-check.sh --witnesses specs/tla/FlakyQuarantine`

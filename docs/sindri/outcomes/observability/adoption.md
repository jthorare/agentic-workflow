# Workflow observability pilot

**Proposed contract.** The new profile key, fixture, error code and test traits require implementation. Do not apply them to a released profile. Use the existing .NET 10 test runner for all six pilots. Use the proposed named repo selector in the developer contract after implementation. The pilot uses only the synthetic demo repository.

## Register the synthetic fixture

1. Add `bug-cohort-v1.json` under `tests/Aw.Sindri.Tests/Outcomes/Fixtures/` in the proposed test harness.
2. Register the case in `tests/Aw.Sindri.Tests/Outcomes/OutcomeReplayTests.cs` with the integration lane and xUnit trait `Outcome=observability`.
3. Use a temporary Sindri home and an isolated checkout named demo. Inject a fake clock and recorded adapter responses. Deny external writes.
4. Load the following case from the test catalog. The common harness supplies the synthetic repository and card IDs, revisions and hashes.

```yaml
caseId: bug-cohort-v1
inputs: { unit: bug, cohort: march-01-07, cutoff: 2026-03-08T00:00:00Z, metric: verified-completion }
```

Register verified-completion with the immutable bug ID as its unit. Register readiness separately with repository ID plus PR number. One completed bug with two eligible PRs and four attempts contributes one bug, two PRs and four effort records. Attempts never enlarge either denominator. Pin the metric revision, intake window and cutoff.

## Enable and replay

The proposed setting `repos[].outcomes.observability` defaults to false. The harness first verifies that omission starts no work. Then it adds this fragment to the demo entry in its temporary `profile/profile.yaml` and validates the profile. Keep other entries unchanged.

```yaml
outcomes:
  observability: true
```

Run from the toolkit root after the harness ships. The test owns registration, profile setup, validation and cleanup. A filter that matches no tests is a failure.

```bash
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "Outcome=observability"
```

The test passes only if the service produces the expected result and the negative control below. A passing replay can describe a blocked card.

## Inspect the evidence

1. In the desktop fixture, open Work and select the DEMO-42 item in ItemSheet. Use the same result and revision as the service test.
2. Choose **Inspect the denominator**. The main example has 10 eligible bugs, 8 verified, 2 open and 6 decisions. Report 0.6 decisions per bug. One missing usage record keeps cost incomplete.
3. Choose **See 4 retry attempts**. Show attempts 2 and 3 for DEMO-42 and attempt 2 each for DEMO-45 and DEMO-48. Preserve the frozen cutoff on return.
4. Close details and restore focus to the originating control. Keep a newer result separate until refresh. Reopening must never apply a decision.

With no first response show “No data yet” and Retry. Display a cached timestamp only when a cached result exists. Disable decisions until refresh succeeds. Distinguish an empty inbox from an unavailable one. Announce expanded state and changed status to assistive technology. Test keyboard return, 390 px width, enlarged text and contrast of 4.5:1 for text and 3:1 for focus.

## Negative control and recovery

Expected redacted diagnostic from the proposed service

```text
SND-OUT-106 source=workflow-runs page=2 cutoff=2026-03-08T00:00:00Z reason=incomplete
```

The metrics owner restores the page and replays the identical cutoff. Suppress the rate until complete. Publish late evidence as a new revision. Repeat the same fixture and assert one result per revision. Never publish raw inputs in the diagnostic.

## Owner controls

Needs You opens the linked item. Only a human token can submit an owner decision. Check this fixture’s version before acting. After the proposed selector ships, use `sindri profile set repos.demo.outcomes.observability true` in the temporary home after preparing the inputs in the developer contract. Run `sindri profile validate` before replay.

## Roll back

Run `sindri profile set repos.demo.outcomes.observability false` and validate again. Confirm that no new work or prompts start and the panel disappears. Keep historical receipts and unanswered Needs You items. Remove the optional key before downgrading to a reader that predates it.

The implementation PR must update `docs/csharp/sindri-profile.md` and `docs/csharp/sindri.md` with the setting, command, expected result and remedy.

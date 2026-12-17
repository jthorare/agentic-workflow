# Production feedback pilot

**Proposed contract.** The new profile key, fixture, error code and test traits require implementation. Do not apply them to a released profile. Use the existing .NET 10 test runner for all six pilots. Use the proposed named repo selector in the developer contract after implementation. The pilot uses only the synthetic demo repository.

## Register the synthetic fixture

1. Add `edit-loss-v1.json` under `tests/Aw.Sindri.Tests/Outcomes/Fixtures/` in the proposed test harness.
2. Register the case in `tests/Aw.Sindri.Tests/Outcomes/OutcomeReplayTests.cs` with the integration lane and xUnit trait `Outcome=production`.
3. Use a temporary Sindri home and an isolated checkout named demo. Inject a fake clock and recorded adapter responses. Deny external writes.
4. Load the following case from the test catalog. The common harness supplies the synthetic repository and card IDs, revisions and hashes.

```yaml
caseId: edit-loss-v1
inputs: { probe: edit-loss-v1, artifact: c84, cohort: editor-on, environment: production, minimum: 30 }
```

Register edit-loss-v1 in the owner-controlled test registry as a fake GET adapter returning aggregate counts. Allow only the named environment and cohort. Never take an endpoint from the card. Test an unregistered ID first and assert zero outbound requests. All observations are recorded fixtures. No credentials or production traffic are needed.

## Enable and replay

The proposed setting `repos[].outcomes.production` defaults to false. The harness first verifies that omission starts no work. Then it adds this fragment to the demo entry in its temporary `profile/profile.yaml` and validates the profile. Keep other entries unchanged.

```yaml
outcomes:
  production: true
```

Run from the toolkit root after the harness ships. The test owns registration, profile setup, validation and cleanup. A filter that matches no tests is a failure.

```bash
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "Outcome=production"
```

The test passes only if the service produces the expected result and the negative control below. A passing replay can describe a blocked card.

## Inspect the evidence

1. In the desktop fixture, open Work and select the DEMO-42 item in ItemSheet. Use the same result and revision as the service test.
2. Choose **Inspect rollout evidence**. At 15 March 12:00 UTC show build c84, 8 of 30 qualifying edits and no losses. The one-day window ends 16 March 00:00 UTC. The watermark is 11:55 UTC.
3. Choose **Inspect missing coverage**. Show 22 edits missing and 12 hours left. Remain pending until coverage is complete. Sparse data at the deadline is unknown. A confirmed breach reopens the card.
4. Close details and restore focus to the originating control. Keep a newer result separate until refresh. Reopening must never apply a decision.

With no first response show “No data yet” and Retry. Display a cached timestamp only when a cached result exists. Disable decisions until refresh succeeds. Distinguish an empty inbox from an unavailable one. Announce expanded state and changed status to assistive technology. Test keyboard return, 390 px width, enlarged text and contrast of 4.5:1 for text and 3:1 for focus.

## Negative control and recovery

Expected redacted diagnostic from the proposed service

```text
SND-OUT-105 probe=unknown environment=production reason=unregistered
```

The release owner restores the approved probe-to-environment binding in the registry and validates it against the local fixture. Never fall back to an arbitrary URL. Repeat the same fixture and assert one result per revision. Never publish raw inputs in the diagnostic.

## Owner controls

Needs You opens the linked item. Only a human token can submit an owner decision. Check this fixture’s version before acting. After the proposed selector ships, use `sindri profile set repos.demo.outcomes.production true` in the temporary home after preparing the inputs in the developer contract. Run `sindri profile validate` before replay.

## Roll back

Run `sindri profile set repos.demo.outcomes.production false` and validate again. Confirm that no new work or prompts start and the panel disappears. Keep historical receipts and unanswered Needs You items. Remove the optional key before downgrading to a reader that predates it.

The implementation PR must update `docs/csharp/sindri-profile.md` and `docs/csharp/sindri.md` with the setting, command, expected result and remedy.

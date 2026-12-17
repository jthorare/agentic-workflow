# Engineering knowledge maintenance pilot

**Proposed contract.** The new profile key, fixture, error code and test traits require implementation. Do not apply them to a released profile. Use the existing .NET 10 test runner for all six pilots. Use the proposed named repo selector in the developer contract after implementation. The pilot uses only the synthetic demo repository.

## Register the synthetic fixture

1. Add `retire-save-v1.json` under `tests/Aw.Sindri.Tests/Outcomes/Fixtures/` in the proposed test harness.
2. Register the case in `tests/Aw.Sindri.Tests/Outcomes/OutcomeReplayTests.cs` with the integration lane and xUnit trait `Outcome=knowledge`.
3. Use a temporary Sindri home and an isolated checkout named demo. Inject a fake clock and recorded adapter responses. Deny external writes.
4. Load the following case from the test catalog. The common harness supplies the synthetic repository and card IDs, revisions and hashes.

```yaml
caseId: retire-save-v1
inputs: { rule: save-reminders@r3, negative: lost-edit, control: valid-overwrite, policy: v2 }
```

Register four recorded adapters in the common harness. The Claude Code, Codex, Cursor and Antigravity entry points are the provider-specific traits below. Each replays lost-edit and valid-overwrite against the same rule digest. Record adapter version, provider version, fixture hash and both observed results. Require loss detection and acceptance of the valid overwrite. Missing or unsupported results stay pending. Synthetic replays test routing only and never authorize a real retirement.

## Enable and replay

The proposed setting `repos[].outcomes.knowledge` defaults to false. The harness first verifies that omission starts no work. Then it adds this fragment to the demo entry in its temporary `profile/profile.yaml` and validates the profile. Keep other entries unchanged.

```yaml
outcomes:
  knowledge: true
```

Run from the toolkit root after the harness ships. The test owns registration, profile setup, validation and cleanup. A filter that matches no tests is a failure.

```bash
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "Outcome=knowledge"
```

For one recorded adapter, run only its trait. These are synthetic replay checks and do not call a model.

```bash
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "OutcomeAdapter=claude-code"
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "OutcomeAdapter=codex"
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "OutcomeAdapter=cursor"
dotnet test --project tests/Aw.Sindri.Tests --filter-trait "OutcomeAdapter=antigravity"
```

The test passes only if the service produces the expected result and the negative control below. A passing replay can describe a blocked card.

## Inspect the evidence

1. In the desktop fixture, open Work and select the DEMO-42 item in ItemSheet. Use the same result and revision as the service test.
2. Choose **Compare removal evidence**. Show both lines proposed for removal, the replacement concurrency test and Cursor pending on valid-overwrite. One correction echoed across adapters counts once.
3. Choose **Retain both instructions**. Reveal that both lines and the failure example remain in place. A draft requires fresh proof across all supported providers and separate owner approval.
4. Close details and restore focus to the originating control. Keep a newer result separate until refresh. Reopening must never apply a decision.

With no first response show “No data yet” and Retry. Display a cached timestamp only when a cached result exists. Disable decisions until refresh succeeds. Distinguish an empty inbox from an unavailable one. Announce expanded state and changed status to assistive technology. Test keyboard return, 390 px width, enlarged text and contrast of 4.5:1 for text and 3:1 for focus.

## Negative control and recovery

Expected redacted diagnostic from the proposed service

```text
SND-OUT-104 provider=cursor version=fixture-v1 missing=valid-overwrite reason=unavailable
```

The adapter maintainer restores the missing recorded result and retries only the Cursor trait. Recheck the rule hash before joining it to the other outcomes. Repeat the same fixture and assert one result per revision. Never publish raw inputs in the diagnostic.

## Owner controls

Needs You opens the linked item. Only a human token can submit an owner decision. Check this fixture’s version before acting. After the proposed selector ships, use `sindri profile set repos.demo.outcomes.knowledge true` in the temporary home after preparing the inputs in the developer contract. Run `sindri profile validate` before replay.

## Roll back

Run `sindri profile set repos.demo.outcomes.knowledge false` and validate again. Confirm that no new work or prompts start and the panel disappears. Keep historical receipts and unanswered Needs You items. Remove the optional key before downgrading to a reader that predates it.

The implementation PR must update `docs/csharp/sindri-profile.md` and `docs/csharp/sindri.md` with the setting, command, expected result and remedy.

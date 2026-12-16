# Evolution

Evolution checks seven days of local Claude Code, Codex, Cursor and Antigravity activity. Coverage depends on each provider’s local files. A signal is a reason to check the evidence. An intentional handoff or normal CI wait can match.

## Antigravity

Choose Antigravity in Agents → New agent or use `sindri agents start --repo web-app --agent agy`. The launcher checks for the CLI and its login marker. Run `agy login` if needed. Both `sindri agents --provider agy --json` and `--provider antigravity` select the same sessions. The collector looks for the UUID in each process’s open presence lock. It falls back to a PID and start time when it cannot find the lock. The launcher uses `agy --conversation UUID` for resume. For conversations, use `sindri transcripts list --provider agy --since 7d --json` and `sindri transcripts show REF --json`. See [the transcript reader](transcripts.md) for the SQLite format and limits.

To generate a workflow that uses Antigravity on every agent node, run `aw-evolution generate handoff --kind workflow --project web-app --agent agy`. The generator accepts both names and writes `"agent": "antigravity"`. Omitting the flag keeps the profile default. See [the launcher](sindri-launcher.md) for the supported policy and login.

Evolution reads prompt history from `~/.gemini/{antigravity-cli,antigravity}/history.jsonl` when present. It groups rows by conversation ID and uses the millisecond timestamp. The daily scanner skips the conversation databases. Only the transcript reader opens them. Installing the Antigravity provider adds the `aw:evolution-agy` PostToolUse hook. It records shell signals and hashes for future run_command calls. Earlier commands cannot be recovered from prompt history. A missing worker, busy database or disabled worker can leave gaps. Set AW_EVOLUTION_DISABLE=1 in the agent environment to disable hook collection.

## Review

The C# installer ships aw-evolution beside Sindri. The worker requires Python 3.9+ and uses only the standard library. The installed service runs daily after a ten-minute startup delay. Set AW_EVOLUTION_DISABLE=1 before starting serve to omit it.

1. After installing, restart Sindri. Run `sindri services run evolution` for an immediate scan. Repeat if the report says partial.
2. Open **Workflows > Evolution** or run `aw-evolution open`. The local HTML report opens in the system browser. It has no JavaScript or remote assets. Reload after scanning.
3. Use `sindri transcripts show transcript:abcdef123456` to check a session. The number after # identifies the source JSONL line. The transcript reader can omit tool calls.
4. Run `sindri proposals --json` and `sindri proposal show <id>` to see the ledger copy. The ledger keeps historical proposals. Use `aw-evolution report` for current counts and outcomes.
5. Run `aw-evolution dismiss poll` to dismiss the polling rule. The installed CLI asks Sindri to reject its proposal when present. A rejection through `sindri proposal reject <id>` takes effect on the next service scan.

A standalone `aw-evolution scan` updates the report without writing proposals.

## Signals

Each rule requires two distinct sessions. The score multiplies affected sessions by a fixed weight.

| Rule | Signal | Weight |
| --- | --- | --- |
| poll | Shell loop with sleep and gh pr view or checks, without the watcher in that command | 4 |
| review | Request to address PR feedback | 4 |
| handoff | Request for a handoff or a prompt to continue from one | 3 |
| continue | Short request to continue | 3 |
| pr | Request to open a PR | 3 |
| rule | Reminder about instructions | 3 |
| workflow | Creating a PR and later checking or reviewing a PR in one session | 2 |
| inline | Identical whitespace-normalized inline script in multiple sessions | 2 |
| retry | Four identical commands in one session | 1 |

The absence of an explicit meta marker cannot identify who orchestrated a session. PR sequences can involve different PRs. The reader counts requests regardless of exit status. It recognizes literal commands and some Codex bridge calls. It never executes transcript code. Computed commands can be missed. Cursor records without timestamps use file modification time.

Inventory covers toolkit scripts and their usage by basename, catalogs in the toolkit and current working directory, hooks, rules, skills, MCP source files, template files, toolkits and selected helpers on PATH. The installed scanner also requests the local workflow list. The inventory cannot establish every agent's permissions.

## Try a change

1. Run `aw-evolution draft poll`. A fixed instruction for the detector becomes a skill edit and a regression test checking the instruction. A separate Git index keeps the working tree unchanged. Inspect the printed diff in the toolkit checkout.
2. After review, `aw-evolution publish poll --repo OWNER/REPO --remote REMOTE --approve` pushes that exact branch to your chosen GitHub remote and opens a draft PR against main. Use only a trusted remote and base. The PR excludes transcript text, evidence and local counts. Scheduled scans cannot publish or merge.
3. After merge, update local main and install. Scans check the instruction in local main, the installed build-info commit and the current toolkit skill. This recognizes squash merges without contacting GitHub. Closed unmerged drafts stay pending.
4. When installation is observed, Evolution records the preceding week's affected-session rate. Seven days later it compares the next week. Fewer than five follow-up sessions give insufficient evidence. A lower rate counts as improved. A flat or higher rate flags the change for review. The same draft cannot be generated twice.

## Generate a helper or workflow

Preview either type locally, even before a finding reaches two sessions.

```sh
aw-evolution generate handoff --kind script
aw-evolution generate handoff --kind workflow --project web-app
```

Each command prints the paths under `$AW_SINDRI_HOME/evolution/drafts/handoff`. Repeating it replaces the preview for that type. For an open finding, use `draft` with the same arguments to create a local review branch. Only one trial per rule can be tracked. Review the branch before publishing.

- Scripts use fixed command arguments without a shell. A draft adds an executable, a dry-run test and an entry in config/commands.toolkit.json. The installer links the helper as `aw-evo-handoff`. Pass `--plan file.json` with e.g. `{"steps":["head","status","diff"]}` to customize it. Available operations are status, diff, head, log, checks, review, watch, diagnose, catalog and rules.
- Workflows use a manual trigger, one to eight agent instructions and an owner notification. A custom plan supplies the instructions in the same steps array. Only provide trusted instructions. Inspection-only prompts are guidance, not a permission boundary. A structural test and `sindri wf validate` run before saving. Import checks the named repo against the live profile. After merging, run `sindri wf create evolution-handoff --file workflows/evolution/handoff.json` from the toolkit checkout. Review it before using `sindri wf activate evolution-handoff`. Follow-up starts when the active spec matches the merged graph. The workflow uses the configured Step agent.


## Limits

Only one worker runs at a time. A pass reads about 1 GiB in chunks of up to 32 MiB per file, with a 105-second read budget and a three-minute service timeout. Partial lines wait for a newline. Lines over 1 MiB are skipped. On POSIX the worker lowers priority and checks peak RSS between files. The 448 MiB threshold is a soft guard. macOS and Linux also check memory pressure. No models run.

Under AW_SINDRI_HOME/evolution the worker stores byte offsets, fingerprints, hashed command signatures, matches, opaque references, reports and experiment state. It drops signals after 21 days. Raw prompts and command bodies remain in source logs. The proposal ledger retains references separately.

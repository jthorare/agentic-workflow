# Evolution

Evolution checks seven days of local Claude Code, Codex and Cursor activity, including subagents. A signal is a reason to check the evidence. An intentional handoff or normal CI wait can match.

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

The draft test checks the text. Follow-up measures behavior. The worker does not synthesize new scripts or orchestration graphs.

## Limits

Only one worker runs at a time. A pass reads about 1 GiB in chunks of up to 32 MiB per file, with a 105-second read budget and a three-minute service timeout. Partial lines wait for a newline. Lines over 1 MiB are skipped. On POSIX the worker lowers priority and checks peak RSS between files. The 448 MiB threshold is a soft guard. macOS and Linux also check memory pressure. No models run.

Under AW_SINDRI_HOME/evolution the worker stores byte offsets, fingerprints, hashed command signatures, matches, opaque references, reports and experiment state. It drops signals after 21 days. Raw prompts and command bodies remain in source logs. The proposal ledger retains references separately.

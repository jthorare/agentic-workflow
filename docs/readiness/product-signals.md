# Product signals

## Sindri item outcomes (PE-1)

Use `sindri ledger --json --after 0` and continue from the last sequence on each page.
Record the last sequence and UTC cutoff with the report. Deduplicate events by sequence.
Group [items](../csharp/sindri/views-jobs-and-sessions.md#items-and-the-queue-api-p3)
by repository and UTC week of `item.created`. Count each item once.

| Question | Measurement |
|---|---|
| How many items finish within seven days? | Divide items with an `item.state-changed` to `done` within seven days by all items created in that cohort. |
| How long does completion take? | For those completions, report median and p90 elapsed time from creation to the first `done` event. |
| What happened to the rest? | Count `cancelled` and still open separately at day seven. Report cohort size alongside the rates. |

Compare only cohorts with seven full days of observations. Keep younger cohorts separate.
Use the ledger's item ID for the join. Publish aggregates without titles, prompts, bodies or actor IDs.

## Judge experiments (PE-2)

The [judge](../csharp/judge.md) runs the prompt sorter in shadow mode by default.
`PromptSortSettings.Default` enables classification and leaves all four scaffolds off.
A classification alone adds no instructions to the prompt.

1. Record the interval, provider, variant and scaffold settings for each cohort.
2. For `ask-check`, run `judge label outcomes` and `judge label status`. Keep missing outcomes separate from disagreements.
3. Compare variants with `judge eval ask-check --variant <name> --labels outcome` on the same frozen set of labelled items.
4. Report the sample size and errors by label. Recheck disagreements against adjudicated labels before enabling a change.

Offline evaluation leaves the live decision chain unchanged. A week-to-week change in completion rates alone cannot establish a variant's effect.

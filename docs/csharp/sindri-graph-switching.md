# Switching agents during a graph run

A run can switch agents up to four times across its `run_agent` nodes, including loop items. A `run_skill` node keeps its single continuation. The next agent is the one a person picked; with no pick it is `codex` after `claude-code`, else `claude-code`. The node closes the first session, confirms with the launcher that it is stopped, and starts the continuation in the same worktree and branch, with its own launch id, its own model pick, a five-line handoff and what is left of the node's timeout. If the first session left every declared output (or a finished skill result), the node completes from it instead. A node a person holds is left alone.

## When Sindri can switch

- **Usage limit.** Claude Code's `StopFailure` hook writes `limit` into the launch's `.turn-failed` file when the error type is `rate_limit` or `billing_error`, or when a local proxy returns HTTP 400 `unknown provider for model <model>`. Codex has no such hook: the watch reads the session's rollout for a `task_complete` whose `codex_error_info` is `usage_limit_exceeded`. Cursor and Antigravity report an error with no type that names a usage limit, so their limits are not detected. `workflow.agent.switchOnLimit: off` in the profile turns this off; the session then ends as before.
- **By hand.** `sindri wf switch <run> <node> [--item <index>]` queues a request on the open launch. The watch waits for the turn to finish and leaves active tools and background work alone. A quota failure can still stop a turn immediately.
- **By pick.** In the app's session sheet the owner picks the agent and model of the next turn (`POST /sindri/sessions/{provider}/{id}/model-pick`). The pick is stored in the same request and waits for the same turn end. If the turn stops on a usage limit first, the pick decides which agent continues. A risk floor, a cap or a pin replaces a picked model that breaks it; the step does not fail. `DELETE` on the route takes the pick back. Only `run_agent` steps take a pick.
- **Stall.** After the idle sweep ends an unreported turn, the workflow allows two seconds before continuing. Set `quota.autoPivotEnabled: false` to disable automatic switches. Manual requests still work.

## Quota and history

For providers with a usage reader, the picker checks included quota at launch. At 80% usage it prefers the cheapest eligible model. A risk floor still applies, and a resumed session with at least 50,000 cache-read tokens keeps its model over a cheaper one. An exhausted provider pauses for an owner decision. Retry checks quota again and grants no extra spend.

A usage window that has started over counts as unused. Unreadable quota stops the node with `SND-QUOTA-002`, and so does a provider with a usage reader that has written no figure on this computer yet.

The proxy reserves each stream once. The workflow checks history length between sessions. At 40,000 events or when Temporal recommends it, the workflow continues as new with the pending launch, handoff, remaining time, prior usage, graph decisions, timers and switch count.

## The picker in the app

**The session's agent (#5696).** The session sheet's header has the same `ModelPickerButton`, with the session's agent and model. `SessionSheetViewModel.ModelPick.cs` feeds it from `modelPick` of `GET /sindri/sessions/{provider}/{id}`. The button is hidden for a session that Sindri did not launch, and off with the reason in its tip when the agent can't be switched. A pick sends `POST /sindri/sessions/{provider}/{id}/model-pick`. The button keeps the name of the agent that still works, and the line below says "codex · gpt-5 takes over when this turn ends." with a **Keep claude-code · opus** button, which sends the `DELETE`. The line goes away when the next turn starts.

**The New agent form's agent (#5696).** The form's Agent field is a `ModelPickerButton` too. It lists Claude Code, Codex and Antigravity with their models, and the start sends the picked `model`. A change of agent drops the model.

**The sheet of an agent at the daily cap (#5696).** `ExtraUsageDecisionSheet` shows at the right of the window when `GET /sindri/quota/extra-usage` has an unanswered ask. It takes no focus by itself and waits while the New agent form or the detail sheet is open. The buttons stand in this order: **Pause**, **Switch agent**, **Allow one request** with an amount in dollars.

An answer sends `POST /sindri/quota/extra-usage-decision`, and the next waiting agent shows. Esc hides the sheet and returns the focus. A Wall pane shows a chip from the session's `quota` field: `▲ Extra-usage` while it asks, `✕ SND-QUOTA-001` after a pause or without an answer. A press on the chip opens the sheet with the focus on **Pause**.

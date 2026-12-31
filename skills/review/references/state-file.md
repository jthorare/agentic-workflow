# Review Reference: State File Schema & Re-Run Carryover

Loaded on demand during Step 8 of `skills/review/SKILL.md`. Full contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/review-file.md`.

## State File (`$AW_DIR/reviews/{number}.json`)

```json
{
  "pr": {
    "number": 14,
    "title": "Email members whose loans are due soon",
    "branch": "feat/due-soon-reminders",
    "owner": "toolshed",
    "repo": "loan-desk",
    "url": "https://github.com/toolshed/loan-desk/pull/14"
  },
  "commit_sha": "<head sha>",
  "last_reviewed_sha": "<head sha>",
  "reviewed_diff_id": "<diff_id from prepare-diff.sh>",
  "risky": true,
  "review_run": 1,
  "previous_run_finding_count": null,
  "lenses": ["reviewer", "verifier"],
  "reviewed_at": "<ISO timestamp>",
  "posted": false,
  "posted_at": null,
  "reviewers": [
    {
      "agent": "reviewer",
      "focus": "tiny diff: logic, fault handling, repo standards",
      "summary": "Two findings in the reminder window and the email lookup.",
      "issues": [
        {
          "id": "reminders-due-soon-drops-last-day",
          "lens_id": "due-soon-drops-last-day",
          "severity": "blocking",
          "path": "src/reminders.py",
          "line": 11,
          "summary": "due_soon drops loans due on the last day of the window",
          "body": "**[blocking] due_soon drops loans due on the last day of the window**\n\n...",
          "type": "inline",
          "source": "review",
          "addressed": false,
          "posted_comment_id": null,
          "thread_id": null
        }
      ]
    }
  ]
}
```

- `lenses` lists every subagent that ran (`formal-check` and `verifier` included).
- Keep any legacy `diff_position` field intact.

## Re-Run Carryover Rules

When `{number}.json` already exists, increment `review_run` and set `previous_run_finding_count` to the old finding count:

1. **`unchanged`**: keep every old finding; update `commit_sha`, `last_reviewed_sha`, and `reviewed_at` only.
2. **`incremental`**: keep every old finding. Matching `id` replaces text, severity, `line`, `lens_id`, `gate`, and drops `line_gone` and `stale`; preserves `addressed`, `posted_comment_id`, `thread_id`, `fix_commit`, `closed_head_sha`, `evidence`, `outcome`, `rejected_reason`, `reply_body`, `replied_at`, `reopened_at`.
3. **`full`**: keep old findings only if `addressed`, or holding `posted_comment_id`, `thread_id`, or `fix_commit`; matching IDs merge per rule 2.
4. **Closed gate findings raised again** (new finding with `gate` whose old entry has `addressed: true`): run before writing:
   ```bash
   source "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
   S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
   bash "$S/gate-reopen.sh" "$AW_DIR/reviews/{number}.json" "{head_sha}"   # <id><TAB>keep|reopen<TAB><reason>
   ```
   - `keep`: preserve the close.
   - `reopen`: the code changed since the close (or exit 2). Set `addressed: false` and drop
     `outcome`, `rejected_reason`, `reply_body`, `replied_at`, `evidence`, `closed_head_sha`, `addressed_at` and
     `addressed_by`, so `/addressReview` takes it up again. Keep `fix_commit`: it names the fix commit when the new run
     changes no code. Set `reopened_at` to the time now (`date -u +%Y-%m-%dT%H:%M:%SZ`), and quote the reason in the report.

Carried findings sit under `agent: "earlier-runs"` unless replaced by a matching new finding.

- **Stale marking (`full` only):** a carried finding with a `path`, `addressed: false`, and `source != "github"` whose `id` is absent after Step 7 (and wasn't cut by the cap of 8) gets `stale: true` — skip when a lens output was missing or an earlier lens did not run this time (`verifier` excluded).
- **Line remapping (all modes):** for every carried finding with `path` and `line` not replaced by a new finding:
  ```bash
  S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/review/scripts"
  line="$(bash "$S/finding-id.sh" map "<path>" "<line>" --from "<old commit_sha>" --to "{head_sha}")"
  ```
  Empty result → save `line: null` and `line_gone: true` (kept on later runs until a new finding or reopened gate finding reclaims it).

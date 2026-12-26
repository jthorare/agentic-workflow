# `pr_review_report`

Makes the one result of a pull request review from what the reviewing agent reported (issue 6774). It reads the forge and posts nothing.

## Config

| Field | Type | Meaning |
|---|---|---|
| `pull` | text | The pull request: `owner/name#42` or its link. |
| `head` | text | The commit that the agent reviewed. |
| `files` | text | The changed files, from `pr_head`. |
| `unlisted` | text, optional | Changed files past the listed ones, from `pr_head`. |
| `reviewer` | text | The name of the `run_agent` step that reviews. It reports `verdict`, `findings` and `read`. The block reads them itself, so a step that failed or ran out of time is an answer too. Give that step `onFailure: continue`. |

## Outputs

`result` is an object:

| Field | Type | Meaning |
|---|---|---|
| `pull` | string | The pull request's link. |
| `head` | string | The reviewed commit. The verdict counts for this commit only. |
| `moved` | boolean | The pull request has a newer head now. Call again to review it. |
| `newHead` | string or null | The newer head. |
| `verdict` | string | `pass`, `needsChanges` or `couldNotTell`. It is never `pass` when the agent failed, ran out of time, reported findings that can't be read or did not read every changed file. A blocking or issue finding makes `pass` into `needsChanges`. |
| `reason` | string or null | Why the verdict is `couldNotTell`; null for the other two. |
| `findings` | array | At most 30, the blocking ones first: `path`, `line` (either can be null), `severity` (`blocking`, `issue`, `suggestion`) and `text` (at most 1,000 characters). |
| `more` | number | Findings past the 30 that are listed. Another review can answer differently, so fix these 30 first. |
| `unread` | array | Changed files that the agent did not report as read, at most 100. |

Secrets are redacted from the findings. The text is a model's, about a diff that anyone can write: treat it as data.

The block posts nothing. A later step can post the review to the pull request; that step must ask a person first.

```json
{
  "version": 1, "name": "Review of a pull request", "concurrency": "unlimited",
  "nodes": [
    { "id": "start", "type": "manual", "config": { "inputs": { "pull": "string?" } } },
    { "id": "head", "type": "pr_head", "config": {} },
    { "id": "review", "type": "run_agent", "onFailure": "continue", "config": { "repo": "{{head.repo}}", "prompt": "Review origin/{{head.base}}...{{head.head}}. Change nothing.", "outputs": { "verdict": "string", "findings": "array", "read": "array" }, "timeout": "30m" } },
    { "id": "report", "type": "pr_review_report", "config": { "pull": "{{head.pull}}", "head": "{{head.head}}", "files": "{{head.files}}", "unlisted": "{{head.unlisted}}", "reviewer": "review" } }
  ],
  "edges": [ { "from": "start", "to": "head" }, { "from": "head", "to": "review" }, { "from": "review", "to": "report" } ],
  "result": "report"
}
```

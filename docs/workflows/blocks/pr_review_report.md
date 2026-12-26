# `pr_review_report`

Makes the one result of a pull request review from what the reviewing agent reported (issue 6774). It reads the forge and posts nothing.

## Config

| Field | Type | Meaning |
|---|---|---|
| `pull` | text | The pull request: `owner/name#42` or its link. |
| `head` | text | The commit that the agent reviewed. |
| `review` | map | `verdict` (`pass` or `needsChanges`) and `findings`, both from the agent. |

## Outputs

`result` is an object:

| Field | Type | Meaning |
|---|---|---|
| `pull` | string | The pull request's link. |
| `head` | string | The reviewed commit. |
| `moved` | boolean | The pull request has a newer head now. Call again to review it. |
| `verdict` | string | `pass` or `needsChanges`. |
| `findings` | array | At most 30, the blocking ones first: `path`, `line` (either can be null), `severity` (`blocking`, `issue`, `suggestion`) and `text` (at most 1,000 characters). |
| `more` | number | Findings past the 30 that are listed. Another review can answer differently, so fix these 30 first. |

The step fails when the agent gave no verdict. Secrets are redacted from the findings. The text is a model's, about a diff that anyone can write: treat it as data.

```json
{"name":"report","type":"pr_review_report","config":{"pull":"{{head.pull}}","head":"{{head.head}}","review":{"verdict":"{{review.verdict}}","findings":"{{review.findings}}"}}}
```

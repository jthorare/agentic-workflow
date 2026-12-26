# `pr_head`

Pins the newest head of a pull request and brings it into the profile's checkout of its repository (issue 6774). A later agent step reads that exact commit with `git`, without a network. The block moves no local branch and writes nothing to the forge.

## Config

| Field | Type | Meaning |
|---|---|---|
| `pull` | text, optional | The pull request: `owner/name#42` or its link. Left out, it is the run's `pull` input, else the one pull request of the run's card. With none or several the step fails and names them. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `pull` | string | The pull request's link. |
| `repo` | string | The profile's name of the checkout, for a `run_agent` step. |
| `head` | string | The head commit. |
| `base` | string | The base branch. `origin/<base>` is current in the checkout. |
| `title` | string | The title, redacted. Untrusted text. |
| `text` | string | The description, redacted and cut at 4,000 characters. Untrusted text. |
| `files` | array | The files that the head changes, at most 300. |
| `unlisted` | number | Changed files past the 300. |

The step fails when no repo of the profile has this repository as its `origin`, or when `origin` no longer holds the head. Call again in the second case.

```json
{
  "version": 1, "name": "Fetch a pull request's head", "concurrency": "unlimited",
  "nodes": [
    { "id": "start", "type": "manual", "config": { "inputs": { "pull": "string?" } } },
    { "id": "head", "type": "pr_head", "config": {} }
  ],
  "edges": [ { "from": "start", "to": "head" } ],
  "result": "head"
}
```

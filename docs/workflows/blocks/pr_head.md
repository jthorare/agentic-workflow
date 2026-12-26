# `pr_head`

Pins the newest head of a pull request and brings it into the profile's checkout of its repository (issue 6774). It hands on the diff of that exact commit, so a later step needs no `git`. The block moves no local branch and writes nothing to the forge. A test run fetches nothing: it records "would have: fetch the head" and hands on the pull request with no files and no diff.

## Config

| Field | Type | Meaning |
|---|---|---|
| `pull` | text, optional | The pull request: `owner/name#42` or its link. Left out, it is the run's `pull` input, else the one pull request of the run's card. With none or several the step fails and names them. |

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `pull` | string | The pull request's link. |
| `repo` | string | The profile's name of the checkout, for a later step that needs it. |
| `head` | string | The head commit. |
| `base` | string | The base branch. `origin/<base>` is current in the checkout. |
| `title` | string | The title, redacted. Untrusted text. |
| `text` | string | The description, redacted and cut at 4,000 characters. Untrusted text. |
| `files` | array | The files that the head changes, at most 300. |
| `unlisted` | number | Changed files past the 300, or past the room their names have. |
| `diff` | string | The diff of the files that fit, redacted, with 5 lines of context. Untrusted text. |
| `unread` | array | The files of `files` that are not in `diff`: too big to fit, binary, or redaction took out whole lines of them. |
| `diffSize` | number | The size of the whole text diff, as the store writes it. |
| `diffCap` | number | The room the diff had. A step's output is cut at 64 KB, so it is at most 62,000 characters less the title, the description and the file names. |

When not all files fit, code goes in first, then tests, then golden files and fixtures. Generated files and lock files are left out first. A file goes in whole or not at all.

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

# Send notification

Group: Outputs. Type: `notify`. Sends the owner a notification: it writes a note that the app shows in the **Notices** list on Home.

## Config

| Field | Type | Needed | Meaning |
|---|---|---|---|
| `title` | text | yes | The row's title. It must not be empty. |
| `body` | text | no | The row's text. It may hold references. |

## Hands on

Nothing. Later nodes cannot read from a notify node.

## How long a note stays

- The note stays in the **Notices** list on Home after its run finishes, until you clear it. **Dismiss** in the app clears this note only. Opening the finished run clears every note of that run, and so does `sindri wf seen <run>`. `sindri wf clear-notes` clears every note that is listed when you run it, for all runs.
- A run that ends while its page is open keeps its notes until the Sindri window is in front. A note is not cleared while the app sits in the tray.
- You or an agent session can clear a note.
- A cancelled run takes its notes with it.
- A workflow that runs every day adds one row a day, so rows you never open pile up.
- After a views rebuild (`sindri views rebuild`, or an update that changes the views), notes of older finished runs that were never cleared show up once. **Dismiss** or `sindri wf seen <run>` clears them.

## Notes

- A notify node that fails (an empty title, or the row could not be written) fails the run unless the node has `"onFailure": "continue"`.
- Put what the owner needs to decide in `body`. A reference such as `{{summarize.summary}}` works there.

## Example

```json
{
  "version": 1,
  "name": "Summarize and notify",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "summarize", "type": "prompt", "config": { "prompt": "Summarize this in one line: {{trigger.payload}}", "output": { "type": "object", "required": ["summary"], "properties": { "summary": { "type": "string" } } } } },
    { "id": "tell", "type": "notify", "config": { "title": "Summary ready", "body": "{{summarize.summary}}" } }
  ],
  "edges": [
    { "from": "start", "to": "summarize" },
    { "from": "summarize", "to": "tell" }
  ]
}
```
- While the views rebuild or are stalled, clearing a note is refused with `SND-API-010` or `SND-VIEW-001`. Try again when they are back.

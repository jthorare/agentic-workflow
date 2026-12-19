# `invariant_gate`

Checks a command's output with exact assertions. No model reads the output: the step parses it and compares values, so a plan, a health probe or a test summary decides a branch the same way every run. It leaves by `pass` when every assertion holds and by `fail` otherwise.

## Config

| Field | Type | Meaning |
|---|---|---|
| `format` | text | `json` reads `input` as JSON and the assertions name dotted paths. `regex` matches `pattern` once against `input` and the assertions name its named groups. |
| `input` | text | The text to check, usually a reference such as `{{plan.stdout}}`. |
| `assertions` | list of text | Each one is `<path> <op> <value>`: `destroy == 0`, `summary.errors <= 2`, `items[0].state != failed`. |
| `pattern` | text | The regex, with named groups such as `(?<destroy>\d+) to destroy`. Needed for `regex`. At most 500 characters. |

Operators are `==`, `!=`, `<`, `<=`, `>` and `>=`. The value is a number, `true`, `false`, `null`, text, or `"quoted text"`. The ordering operators need a number on both sides. A JSON path is `a.b[0].c`, with or without a leading `$.`.

## Outputs

| Field | Type | Meaning |
|---|---|---|
| `passed` | boolean | True when every assertion held. |
| `reason` | string | Empty on a pass. On a fail, each broken assertion and the value that was found, joined with `; `. |
| `checked` | number | How many assertions ran. |

## Fails closed

The gate never passes on something it could not read. These all leave by `fail` with a reason:

- `json` input that is not JSON, or a path that is not in it.
- A `regex` pattern that does not match the input, a named group that did not match, or a match that takes longer than 1000 ms.
- Input longer than 1,000,000 characters.
- An ordering assertion on a value that is not a number.

A mistake in the config itself (an unknown `format`, an assertion with no operator, no assertions) fails the node. `sindri wf validate` finds those before the run, and checks that each assertion names a group the pattern has.

## Example

Stop before an apply when a Terraform plan would destroy anything:

```json
{
  "version": 1, "name": "Plan gate",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "check", "type": "invariant_gate", "config": {
        "format": "regex",
        "input": "Plan: 2 to add, 0 to change, 0 to destroy.",
        "pattern": "(?<add>\\d+) to add, (?<change>\\d+) to change, (?<destroy>\\d+) to destroy",
        "assertions": ["destroy == 0"] } },
    { "id": "ok", "type": "notify", "config": { "title": "Plan is safe to apply" } },
    { "id": "stop", "type": "notify", "config": { "title": "Plan is not safe: {{check.reason}}" } }
  ],
  "edges": [
    { "from": "start", "to": "check" },
    { "from": "check", "output": "pass", "to": "ok" },
    { "from": "check", "output": "fail", "to": "stop" }
  ]
}
```

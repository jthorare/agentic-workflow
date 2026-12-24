# Shared boards

A shared board is a board that another computer can run. It is a folder `templates/boards/<id>/`:

| File | Holds |
|---|---|
| `board.yaml` | the columns, the stages, the other bindings and the settings |
| `workflows/<slug>.yaml` | one workflow graph each, with `@board.<setting>@` where a computer differs |
| `CHANGES.md` | what changed in each version |

`version` is a whole number. It grows by 1 with every change of the folder.

## board.yaml

The shape is `schemas/board-definition.schema.json`. A field that the schema does not know is refused. So is every
`null`: leave the line out.

```yaml
definition: 1
id: idea-to-shipped
version: 1
columns: [Backlog, To Do, In Progress, Drafts, In Review, Done]
stages:                       # what a card goes through; the status line uses these words
  - { id: design, title: Design, column: To Do,       workflow: stage-todo-design,       then: In Progress, gives: [design, approvedBy] }
  - { id: build,  title: Build,  column: In Progress, workflow: stage-in-progress-build, then: Drafts, needs: [design], gives: [branch, commit, pull] }
bindings:                     # column bindings that are not stages
  - { column: In Review, on: exit, workflow: stage-review-leave }
  - { column: In Progress, on: enter, workflow: triage-in-progress-bugfix, filter: { issueKeyPrefix: BUG- } }
events:                       # workflows that no column starts
  - { id: checks,   workflow: event-pr-ci-failed }
  - { id: conflict, workflow: event-pr-conflict, paused: true }
settings:
  repo:          { type: repo,   required: true }
  agents.build:  { type: agent,  default: none }
  reviewers:     { type: logins, default: [] }
  budget.tokens: { type: number, default: 3000000 }
  shipped:       { type: choice, options: [merged, good-version, check], default: merged }
```

| Part | Fields |
|---|---|
| stage | `id`, `title`, `column`, `workflow`; optional `then`, `needs`, `gives`, `filter`, `inputs`, `paused` |
| binding | `column`, `on` (`enter`, `exit` or `action`), `workflow`; `action` exactly when `on` is `action`; optional `then`, `inputs`, `filter`, `paused` |
| event | `id`, `workflow`; optional `paused` |
| setting | `type`; optional `required`, `default`; `options` for a `choice` only |
| `filter` | `hasIssue`, `hasPr`, `issueKeyPrefix`, `sourceKind`, `titleContains` |

`paused: true` puts the workflow on the board but does not start it. The default is `false`.

Ids and workflow names are lower-case words with `-`, at most 63 characters. Column names, titles and action names are
one line of at most 80 characters. An input value and a filter text are at most 300 characters. A list or a map holds at
most 200 entries. Column names differ in more than case. Stage ids differ from each other, and so do event ids.

An error names the rule and the line or the entry. It never repeats a name or a value from the file.

## Settings

In a workflow file a setting stands as `@board.<setting>@`: `agent: "@board.agents.build@"`.

- A place that is exactly one setting keeps its type, so a number stays a number.
- When the setting is `none`, applying the board leaves the line out. The step then takes the owner's order of agents.
- Sindri fills the settings before it saves a workflow. The engine never sees them.
- A setting's name starts with a lower-case letter and holds letters, digits, `.` and `-`.
- Settings of the types that hold a name (`repo`, `connection`, `logins`, `team`, `state`, `label`, `path`, `link`,
  `text`, `branch`, `command`) have no value in the shared folder. Each computer gives its own. The only default they
  take is `none`; `logins` also takes `[]`.
- A `number` has a number as its default, an `agent` the name of an agent program or `none`, and a `choice` one of its
  `options`.

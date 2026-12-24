# Shared boards

A shared board is a board that another computer can run. It is a folder `templates/boards/<id>/`:

| File | Holds |
|---|---|
| `board.yaml` | the columns, the stages, the other bindings and the settings |
| `workflows/<slug>.yaml` | one workflow graph each, with `@board.<setting>@` where a computer differs |
| `CHANGES.md` | what changed in each version |

`version` is a whole number. It grows by 1 with every change of the folder.

## board.yaml

The shape is `schemas/board-definition.schema.json`. A field that the schema does not know is refused.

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
events:                       # workflows that no column starts
  - { id: checks, workflow: event-pr-ci-failed }
settings:
  repo:          { type: repo,   required: true }
  agents.build:  { type: agent,  default: none }
  reviewers:     { type: logins, default: [] }
  budget.tokens: { type: number, default: 3000000 }
```

## Settings

In a workflow file a setting stands as `@board.<setting>@`: `agent: "@board.agents.build@"`.

- A place that is exactly one setting keeps its type, so a number stays a number.
- When the setting is `none`, applying the board leaves the line out. The step then takes the owner's order of agents.
- Sindri fills the settings before it saves a workflow. The engine never sees them.
- Settings of the types that hold a name (`repo`, `connection`, `logins`, `team`, `state`, `label`, `path`, `link`,
  `text`) have no value in the shared folder. Each computer gives its own.

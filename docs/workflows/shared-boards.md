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

Board, stage and event ids and choice options are lower-case words with single `-`, at most 63 characters. A workflow
name follows the workflow rule: lower-case letters, digits and `-`, starting with a letter or digit, at most 63. Column
names, titles and action names are one line of at most 80 characters, with no U+FEFF. An input value and a filter text
are at most 300 characters. A list or a map holds at most 200 entries. Column names differ in more than case. Stage ids
differ from each other, and so do event ids.

The reader refuses what a live board would refuse:

- an entry that starts on entering a column and whose `then` is that column, paused or not;
- stages and bindings that send a card round in a circle (a paused one does not count, a filtered one does);
- two stages or `enter` bindings with the same column and workflow, or two bindings with the same column, `on`,
  workflow and action.

The reader and the schema differ in two places. A character outside the basic plane, such as an emoji, counts as two
against the reader's limits and as one against the schema's. Write numbers as plain digits: the reader refuses `1.0`
for `definition` or `version`, and an exponent such as `1e6`.

An error names the rule and the entry by its position, such as `stage 2, 'then'`. It never gives a line, and it never
repeats a name or a value from the file.

The reader takes JSON. The step that turns `board.yaml` into JSON comes with the loader, in a later pull request. The
YAML parser's own message can hold a name from the file, so the loader must replace it.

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

## The public check

This repo is public, so nothing reaches it before this check passed:

```bash
sindri public check <file or folder>... [--repo <clone>] [--public-only] [--json]
```

It prints file, line and rule, and never the text it found. Exit 0 is clean, 1 is hits, 2 is "could not check".
2 is never a pass.

| Rule | Refuses |
|---|---|
| 3 | links, mail addresses, ticket keys, ids, `@names`, absolute paths, host names and secrets |
| 4 | a private name of this computer: from the profile, the Linear tables, the git remotes, the user and host |
| 5 | in Markdown files: a word this repo does not use on main |

The private names stay in memory and are never written anywhere. With a Linear source in the profile, an empty
Linear table is exit 2: the check can't know the names. `--public-only` skips rule 4 on a computer that has no
private names to protect, and says so in its last line.

The names are read from one Sindri home, `AW_SINDRI_HOME` (default `$AW_STATE_DIR/sindri-app`), and the last line of
the output says which. They are in the home of the person who works with them, not in a team's scratch home. A home
with no names is exit 2.

In a diff file (`.diff`, `.patch`) only added and removed lines count, not the context lines. 
A finding on a removed line says `(removed line)`: the text is already public.

`--repo` names a clone of this repo. The check reads what main publishes from it, as the remote of this repo has it. Text that main already publishes
passes rule 3, except a secret.

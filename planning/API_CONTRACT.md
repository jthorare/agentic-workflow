# API Contract -- Sindri CLI

The toolkit has no HTTP API since the MCP bridge was retired (R2 stage B). This file keeps the Sindri CLI's output contract.

## Sindri CLI

Its commands are listed in `docs/sindri/README.md`, and its error codes in `docs/sindri/errors.md`.

Output contract:

- State is reported in plain-text words (`ok`, `warn`, `fail`); no color is needed to read it.
- Every read command takes `--json`.
- Exit codes: `0` ok, `1` attention needed, `2` error.
- Errors carry a stable code, `SND-<AREA>-<NNN>`.

## `sindri mate watch`

`sindri mate watch --until-event [--after CURSOR] [--for DURATION] [--json]` waits for one batch of Mate events (issue 5730; docs/csharp/sindri.md "Watching for events").

Readable output is one line per event, `<sequence> <card or -> <kind> <subject> <code>`, then `cursor <n>` (or `historyAfter <n>` for more history):

```
41 crd_1 run failed build@1:4
42 crd_1 moved
cursor 42
```

`--json` prints the API body: `{"events":[{"sequence":41,"kind":"run.failed","card":"crd_1","subject":"build@1:4"}],"cursor":42,"history":false,"timedOut":false}`.

Exit 0 a batch or history; 1 `--for` passed, no output; 2 usage or a refused cursor; 3 a watch already runs; 4 disconnected or not running; 5 progress or scan store unusable. Errors go to stderr as `<code> <message>` and leave stdout empty.


# Context engine

Answers "what code and docs matter for this?" with citations: the product map, records from GitHub, Slack and Linear, and search. The root `AGENTS.md` still applies.

| Project | Holds |
|---|---|
| `Aw.Context.Core` | Domain types, ranking, the `IContextEngine` facade, ports, errors |
| `Aw.Context.Features` | One folder per use case (`QueryContext`, `BuildMap`, `SyncSources`) |
| `Aw.Context.Infrastructure` | `context.db`, graphify, git and source adapters, scrubbers |

## Rules

- No Sindri type and no reference to Sindri. Sindri uses the facade in Core, and its Host calls only the `Add…()` methods.
- Every text that enters or leaves goes through the scrubbers in `Aw.Context.Infrastructure/Scrubbing`. Never log record text.
- Source text is untrusted data. It never becomes an instruction or a permission.
- Connectors live in `src/Connectors` and know no Context type. The Sindri Host maps them to `RecordFeed`.
- The symbol index is another package, `src/CodeIndex`.
- A schema change is a new numbered migration, tested on a copy of the previous schema. Never edit an old one.

Reference: `docs/csharp/sindri-context.md` for the code and `docs/sindri/context.md` for the commands and the profile keys.

## Tests

```bash
heavy --light dotnet test --project tests/Aw.Context.Tests --filter-class <Class>
heavy --light dotnet test --project tests/Aw.Context.Testing.Tests   # the fixture's own tests
```

A ranking change needs numbers from before and after: `node scripts/scoping-bench.mjs --questions tests/fixtures/scoping/<repo>/questions.yaml`.

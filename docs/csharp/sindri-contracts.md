# The wire contract (Aw.Sindri.Contracts)

`src/Sindri/Aw.Sindri.Contracts` holds what goes over Sindri's wire. The server's Host, the desktop app and the phone app reference it. `ARCH-CONTRACT-001` (`tests/Aw.Architecture.Tests/Rules/ContractBoundaryRules.cs`) keeps logic and I/O out of it.

| Folder | Holds |
|---|---|
| `Errors/` | `ProblemWire`, the part of a refused call's answer that a client acts on, and `SindriErrorCodes`, the codes it compares |
| `Routes/` | `SindriRoutes`, the paths that more than one program names, and the attributes that name a request's endpoint and command |
| `Json/` | One JSON context per area, and `SindriContractsJson.Resolver`, which combines them |

The records the desktop app mirrors in `Aw.Sindri.Ui/Api` move here in the next change. Until then, add a record here only when two programs need it.

## Add a record

1. Put the record in the folder of its area. Give each property a default when the server may leave it out.
2. Override `ToString()` to return `"<Name>(hidden)"` when a property holds a secret.
3. Add a `[JsonSerializable]` row to the area's context. A new area gets its own context and a place in `SindriContractsJson.Resolver`.
4. Read it through `AwJson.CreateOptions(SindriContractsJson.Resolver)`.

## Rules to know

1. An assembly that declares typed ids needs `VogenDefaults.cs`. It is here already, copied word for word (`docs/csharp/typed-ids.md`).
2. The JSON generator can't see what Vogen generates. Name an id's converter in your own code, as `docs/csharp/typed-ids.md` shows.
3. Commit `packages.lock.json` without a runtime identifier in it. `scripts/dotnet-verify-packages.sh` checks the lock files.
4. The project has no Core, Features, Infrastructure or Host layer, so `Packages.Unshaped` lists it.
5. A new architecture rule needs a record in `rules/engineering/csharp/`. `node scripts/check-rules.mjs` fails without one (`RULE-COVER-002`).
6. `SindriJsonContext` in the Host takes no new row (`ClosedContextTests`). Contract records go in the contexts here.
7. The project does not set `AwTrackPublicApi`, so it has no `PublicAPI.*.txt`. All its callers build in this repo, and the compiler checks them.

## The package graph

`deps.yaml` declares the package `SindriContracts` with `routeContractFor: Sindri`. `node scripts/check-deps.mjs` then reads the route constants here as no call to the server. A client that uses `SindriRoutes` still counts as a caller of Sindri's HTTP API.

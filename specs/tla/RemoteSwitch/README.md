models: src/Sindri/Aw.Sindri.Features/RemoteAccess/RemoteSwitch.cs src/Sindri/Aw.Sindri.Host/Remote/RemoteStart.cs src/Sindri/Aw.Sindri.Host/Remote/RemoteListener.cs
# RemoteSwitch

Turning Sindri's remote port on and off (`docs/sindri/remote.md`). The pair codes and the revoke have their own model, `RemotePairing`.

## What it models

- Serve's start reads the record, then opens the port when it says on.
- `sindri remote off` records off, then closes the port.
- `sindri remote on` opens the port, then records on.
- The three can arrive in any order. Each one holds the turn over both of its steps (`RemoteSwitch`). Sindri's command gate also runs one command at a time, so an on and an off never mix over HTTP. Serve's start is no command, and the model doesn't count on the gate.

## Properties

| Name | In plain words |
|---|---|
| `TypeOK` | Every variable stays in its set. |
| `OffMeansClosed` | When no call is running and the record says off, nothing listens on the port. |
| `OnMeansOpen` | When no call is running, serve has started and the record says on, the port is open. |

## Bounds

One start, 2 offs and 2 ons, from either record. The model has no port that fails to open and no ledger write that fails. `scripts/tlc-check.sh --witnesses specs/tla/RemoteSwitch` runs the check and the gaps.

## Gaps

Each file in `gaps/` must fail on the invariant its first line names.

- `OffDuringOpen.cfg`: without turns, an off that lands while the start opens the port leaves it open.
- `OnDuringClose.cfg`: without turns, an on that lands while an off closes the port ends on with a closed port. The command gate prevents this order today; it was never seen in the running code.
- `OffAbandoned.cfg`: an off that stops when its caller hangs up leaves the port open.
- `Reach*.cfg`: the model reaches an off that arrives during the open, and an on after an off.

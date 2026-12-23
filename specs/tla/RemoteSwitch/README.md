models: src/Sindri/Aw.Sindri.Features/RemoteAccess/RemoteSwitch.cs src/Sindri/Aw.Sindri.Host/Remote/RemoteStart.cs src/Sindri/Aw.Sindri.Host/Remote/RemoteListener.cs
# RemoteSwitch

Turning Sindri's remote port on and off (`docs/sindri/remote.md`). The pair codes and the revoke have their own model, `RemotePairing`.

## What it models

- Serve's start reads the record, then opens the port when it says on.
- `sindri remote off` closes the port, then records off. When another call has the turn, it closes the port before its own turn too.
- `sindri remote on` opens the port, then records on.
- An off sets a mark in memory, and while it is set the port refuses every request. A start or an on that bound the port looks for an off that came in and waits for its turn. It then closes the port by itself, and it never clears that off's mark.
- The three can arrive in any order. Each one holds the turn over both of its steps (`RemoteSwitch`). Nothing else keeps them apart: serve's start is no command, and an off doesn't wait for the command gate.

## Properties

| Name | In plain words |
|---|---|
| `TypeOK` | Every variable stays in its set. |
| `OffMeansClosed` | When no call is running and the record says off, nothing listens on the port. |
| `OffRefusesAtOnce` | From an off's first step to its end, the port refuses every request, also while the off waits for its turn. |
| `OvertakenCloses` | An on that goes on to its record while an off waits left the port closed. |
| `OnMeansOpen` | When no call is running, serve has started and the record says on, the port is open. |

## Bounds

One start, 2 offs and 2 ons, from either record. The model has no port that fails to open and no ledger write that fails. For a failed write the code keeps its own mark (`RemoteConnections.Off`), which `RemoteAccessServiceTests` checks. `scripts/tlc-check.sh --witnesses specs/tla/RemoteSwitch` runs the check and the gaps.

## Gaps

Each file in `gaps/` must fail on the invariant its first line names.

- `OffDuringOpen.cfg`: without turns, an off that lands while the start opens the port leaves it open.
- `OnDuringClose.cfg`: without turns, an on that lands while an off closes the port ends on with a closed port.
- `OnForgetsTheOff.cfg`: an on that doesn't look for an off that came in meanwhile takes requests again while that off still waits.
- `OffAbandoned.cfg`: an off that stops when its caller hangs up leaves the record on, so the next start opens the port again.
- `OnlyClosedEarly.cfg`: an off that closes the port before its turn only, and not in it, leaves open a port that the start opened meanwhile.
- `Reach*.cfg`: the model reaches an off that arrives during the open, and an on after an off.

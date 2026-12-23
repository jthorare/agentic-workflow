models: src/Sindri/Aw.Sindri.Core/Remote/RemoteConnections.cs src/Sindri/Aw.Sindri.Host/Remote/RemoteGate.cs src/Sindri/Aw.Sindri.Infrastructure/Remote/PairedDeviceSql.cs src/Sindri/Aw.Sindri.Features/RemoteAccess/RevokeDeviceService.cs
# RemotePairing

The pairing and revoke rules of Sindri's remote port (`docs/sindri/remote.md`).

## What it models

- The owner mints a pair code. One code is active at a time. A code expires. A wrong code changes nothing.
- A client's exchange compares and uses the code in one step (`PairedDeviceSql`, one `UPDATE`).
- A connection looks its device up, registers with the device's list, reads the revoke mark again, then goes live (`RemoteGate`).
- A revoke writes the mark, then cancels what the device has registered (`RevokeDeviceService`). These are two steps.

## Properties

| Name | In plain words |
|---|---|
| `TypeOK` | Every variable stays in its set. |
| `NoLiveConnectionAfterRevoke` | Once a revoke has finished, the device has no live connection. |
| `AtMostOneDevicePerCode` | One code pairs at most one device. |
| `ExpiredCodeNeverPairs` | An expired code pairs nobody. |
| `ActiveCodeCanPair` | While a code is active, the right code can pair, whatever wrong codes came before. |

## Bounds

2 devices, 2 connections, one active code at a time. `scripts/tlc-check.sh --witnesses specs/tla/RemotePairing` runs the check and the gaps.

## Gaps

Each file in `gaps/` must fail on the invariant its first line names.

- `CheckThenRegister.cfg`: a connection that reads the revoke mark before it registers stays live after the revoke.
- `ReadThenConsume.cfg`: an exchange that reads the code and uses it in two steps pairs two devices.
- `Reach*.cfg`: the model reaches a live connection, an expired code, a cancel and a re-check close.

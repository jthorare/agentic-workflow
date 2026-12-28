models: src/Sindri/Aw.Sindri.Core/Billing/QuotaLedger.cs


- **Models:** the billing governor's quota reservations (`src/Sindri/Aw.Sindri.Core/Billing/QuotaLedger.cs`, Boards PR 10). A stream reserves its worst-case cost before it starts and renews the lease on a heartbeat (every 60 s in the code). A lease that runs out (5 min) moves the reservation to aborting, and the slot is released only after the caller aborted the upstream stream. A settled or aborted stream counts its worst case as spent. Safety only: nothing here checks that an aborting stream is eventually released (the sweeper retries it through `Expire`). Not modelled: the choice of stage (included allotment, cheaper tier, extra usage), real costs below the worst case, and the proxy that does the abort.
- **Checks:** `LiveStreamAlwaysHoldsReservation` (a running stream always holds a reservation) and `CapCoversLive` (spent plus the running streams never pass the daily cap), plus `TypeOK`.
- **Bounds:** `QuotaAndPairing.cfg`: 2 streams, cap 2, lease 2 ticks, 4 ticks. `QuotaTightCap.cfg`: cap 1, so the first stream fits at exactly the cap and the second is refused.

## Known gaps (`gaps/*.cfg`)

| Config | Fails | What TLC shows |
|---|---|---|
| `gaps/ReclaimBeforeAbort.cfg` | `CapCoversLive` | The lease runs out and the slot is reclaimed under a running stream with no cost booked: a second stream reserves it and the two live streams pass the cap |

Run: `scripts/tlc-check.sh --witnesses specs/tla/QuotaAndPairing`.

When `QuotaLedger.cs` changes how it reserves, renews, expires or releases, update the spec.

# Harness runtime: billing governor

Boards PR 10 is built in pieces. This page covers the first: the quota reservations and the stage choice. Nothing calls them yet, so behavior is unchanged.

## Quota reservations (`Core/Billing/QuotaLedger.cs`)

A stream reserves its worst-case cost before it starts. The ledger refuses a reservation when spent plus held plus the new amount would pass the daily cap (`SND-QUOTA-001`).

1. `Reserve` holds the slot and starts a lease (5 minutes by default).
2. `Heartbeat` renews the lease. The proxy will send one every 60 seconds.
3. `Settle` ends a stream that finished: the slot is released and the real cost counts as spent.
4. `Expire` finds leases that ran out and moves them to `Aborting`. The slot is still held.
5. The caller cuts the upstream HTTP stream, then calls `Aborted`. Only that releases the slot.

So a stream that is still running always holds a reservation, and a slow stream past 5 minutes can't push the day's spend over the cap, as long as each stream stays within its reserved worst case: the proxy must cut a stream at that amount, because the ledger records a settled cost above it as it was. The ledger is in memory and never resets: whoever creates it owns the day boundary, and a restart reopens the cap. `Expire` lists an aborting reservation again on every call until `Aborted` releases it, so a sweeper that crashed or an abort that failed is retried; the abort must be safe to repeat. `specs/tla/QuotaAndPairing` checks both rules with TLC; `gaps/ReclaimBeforeAbort.cfg` shows what breaks when the slot is reclaimed at lease expiry instead.

## Stage choice (`QuotaStages.Choose`)

1. Primary provider below the soft cap (default 80 percent): its included allotment.
2. Otherwise a cheaper tier of the same provider, or a secondary provider below the soft cap.
3. Only then extra usage, which costs money and needs the owner's choice in the UI.

A usage reader that can't say is `SND-QUOTA-002`, never a reason to move up a stage.

## Not built yet

The loopback proxy, the heartbeat sender, the profile keys (`harness.billing.softCapPct`, `harness.proxy.enabled`), the router, `sindri quota`, doctor checks and the UI sheet come in the next PRs of the series.

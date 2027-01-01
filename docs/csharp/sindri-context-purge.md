# Deleting an old map version

Part of [sindri-context.md](sindri-context.md).

One version of a large map is hundreds of thousands of rows. The store first sets it to `building` with
`key_version` -1, so no read lists it. Then it deletes the rows 5,000 at a time with a pause, so other writers wait less than
a few seconds. A stopped run leaves only such a hidden version, and the next run finishes it. The run also stops when the
write-ahead log passes 1 GB. A backtest picks only versions the purge keeps.

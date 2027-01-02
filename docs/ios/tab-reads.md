# When the phone's tabs read

One `SindriApiClient` per computer serves the tabs and the event stream.

- **On connect**: `HomeViewModel.ReadAll` reads the visible tab and Needs You side by side. Neither waits for the other.
- **After an event**: `EventReach` names the event types that can't change a tab. Every other type reads it, also one the app doesn't know.
- **When a tab comes up**: Boards, Needs You and Usage read if such an event came, or if their last read is over a minute old. Mate and Wall read each time.
- **Boards**: one call reads the shown board and the list of boards. The list alone is read only when no board is known or the known one is gone. Another column reads nothing.
- **Unchanged answers**: Needs You sends its tag. A 304 counts as read up to the event the call waited for.
- **Limits**: a read gives up after 15 s and a write after 30 s (`RemoteSindri`).
- **The credential**: `KeptSecrets` keeps it in memory while the app is open. A 401, a new pairing, a removal, the lock and leaving the app drop it. The link itself reads the keychain each time.
- **Before the first read**: `SnapshotCache` keeps the last board, the words of Needs You and the usage figures of each computer. The app opens on the computer that was connected last and draws them at once, with the line "As of 09:41". Nothing can be moved, sent or answered, and no sheet opens over the board, until that tab was read again.
- **Where that is kept**: `snapshots/` in the app's folder, encrypted by iOS (`NSFileProtectionComplete`) and out of backups. Card notes and answer buttons aren't written. A file is written at most every 30 s, and when the app leaves the screen.
- **When it is deleted**: when a computer is removed, paired again, given another address or trusted under another fingerprint, when the computer removed this phone, and when the running app locks. An app that starts locked deletes nothing and shows nothing before the unlock.

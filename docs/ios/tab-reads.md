# When the phone's tabs read

One `SindriApiClient` per computer serves the tabs and the event stream.

- **On connect**: `HomeViewModel.ReadAll` reads the visible tab and Needs You side by side. Neither waits for the other.
- **After an event**: `EventReach` names the event types that can't change a tab. Every other type reads it, also one the app doesn't know.
- **When a tab comes up**: Boards, Needs You and Usage read if such an event came, or if their last read is over a minute old. Mate and Wall read each time.
- **Unchanged answers**: Needs You sends its tag. A 304 counts as read up to the event the call waited for.
- **Limits**: a read gives up after 15 s and a write after 30 s (`RemoteSindri`).
- **The credential**: `KeptSecrets` keeps it in memory while the app is open. A 401, a new pairing, a removal, the lock and leaving the app drop it. The link itself reads the keychain each time.

using Aw.Kernel;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Core.Remote;

/// <summary>
/// The pair codes, the paired devices and the on/off state of remote access (ledger migration 33, boards PR 13). The store never sees a pair code or a device
/// token, only their SHA-256 (<see cref="RemoteSecrets.Hash"/>). A ledger older than the migration reads as on, with no devices.
/// </summary>
public interface IPairedDeviceStore
{
    /// <summary>Reads this home's install id: 32 hex characters made once, the same on every read. It names the host to a client.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The id.</returns>
    public ValueTask<Result<string>> InstallKey(CancellationToken cancellationToken);

    /// <summary>Reads whether remote access is on.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The state; <see cref="RemoteState.Default"/> (on) when nobody ever changed it.</returns>
    public ValueTask<Result<RemoteState>> State(CancellationToken cancellationToken);

    /// <summary>Turns remote access on or off.</summary>
    /// <param name="enabled">The new state.</param>
    /// <param name="actor">Who changed it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The state as written.</returns>
    public ValueTask<Result<RemoteState>> SetEnabled(bool enabled, string actor, CancellationToken cancellationToken);

    /// <summary>Stores a new pair code and retires every older code that could still pair, so one code is active at a time.</summary>
    /// <param name="codeHash">The code's SHA-256.</param>
    /// <param name="life">How long it pairs for.</param>
    /// <param name="mintedBy">The actor that made the code; the device it pairs carries it (<see cref="PairedDevice.PairedBy"/>).</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>When it expires.</returns>
    public ValueTask<Result<PairCodeMinted>> Mint(string codeHash, TimeSpan life, string mintedBy, CancellationToken cancellationToken);

    /// <summary>
    /// One pairing attempt, in one transaction: the code is consumed only by the statement that also tests that it is unused, not replaced and unexpired, and the device row
    /// is inserted with it. A wrong code changes nothing: a 128-bit code that lives 5 minutes needs no lockout, and a lockout would let any local process block the owner.
    /// </summary>
    /// <param name="codeHash">The presented code's SHA-256.</param>
    /// <param name="tokenHash">The new device token's SHA-256.</param>
    /// <param name="name">The device's name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The paired device, or an attempt with no device.</returns>
    public ValueTask<Result<PairAttempt>> Pair(string codeHash, string tokenHash, string name, CancellationToken cancellationToken);

    /// <summary>Whether a code would pair right now. It only reads, so a caller past the cap on wrong codes can be answered without a write.</summary>
    /// <param name="codeHash">The presented code's SHA-256.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True while the code is unused, not replaced and unexpired.</returns>
    public ValueTask<Result<bool>> Pairs(string codeHash, CancellationToken cancellationToken);

    /// <summary>Lists every device, revoked ones included, newest pairing first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The devices.</returns>
    public ValueTask<Result<IReadOnlyList<PairedDevice>>> Devices(CancellationToken cancellationToken);

    /// <summary>Finds the device a token belongs to, revoked or not.</summary>
    /// <param name="tokenHash">The presented token's SHA-256.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The device, or null when no device has that token.</returns>
    public ValueTask<Result<PairedDevice?>> FindByToken(string tokenHash, CancellationToken cancellationToken);

    /// <summary>The re-check a connection makes after it registered itself: is the device still unrevoked right now?</summary>
    /// <param name="id">The device.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True while 'revoked_at' is null; false for a revoked or unknown device.</returns>
    public ValueTask<Result<bool>> IsLive(DeviceId id, CancellationToken cancellationToken);

    /// <summary>Revokes a device. Committed before the caller cancels the device's open connections.</summary>
    /// <param name="id">The device.</param>
    /// <param name="actor">Who revoked it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The device as revoked (unchanged when it already was); SND-REMOTE-007 when there is none.</returns>
    public ValueTask<Result<PairedDevice>> Revoke(DeviceId id, string actor, CancellationToken cancellationToken);

    /// <summary>Stores where Apple reaches a device, in place of the address it gave before.</summary>
    /// <param name="id">The device.</param>
    /// <param name="token">Apple's device token. Never logged, never printed.</param>
    /// <param name="categories">The switches to change, if any.</param>
    /// <param name="environment">Which of Apple's services made the token: 'sandbox' or 'production'.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>False when the device is revoked or unknown: nothing was stored.</returns>
    public ValueTask<Result<bool>> SetPushAddress(DeviceId id, string token, string environment, PushCategoryChanges? categories,
        CancellationToken cancellationToken);

    /// <summary>Forgets a device's address, so it gets no notifications.</summary>
    /// <param name="id">The device.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>False when the device is revoked or unknown (a revoke forgot the address already).</returns>
    public ValueTask<Result<bool>> ForgetPushAddress(DeviceId id, CancellationToken cancellationToken);

    /// <summary>Lists the devices that have an address, revoked ones excluded, the address given last first. Whether each is still live is the caller's test.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Each device with its address. The address is never logged or printed.</returns>
    public ValueTask<Result<IReadOnlyList<(PairedDevice Device, PushAddress Address)>>> PushTargets(CancellationToken cancellationToken);

    /// <summary>Forgets an address Apple no longer knows, on every device that holds it, unless the device gave it after Apple found it dead.</summary>
    /// <param name="token">Apple's device token. Never logged, never printed.</param>
    /// <param name="goneSince">When Apple found it dead; null forgets it whenever it was given.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the ledger's error.</returns>
    public ValueTask<Result<Unit>> ForgetGonePushAddress(string token, DateTimeOffset? goneSince, CancellationToken cancellationToken);

    /// <summary>Notes that a device made an authenticated request now.</summary>
    /// <param name="id">The device.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the ledger's error.</returns>
    public ValueTask<Result<Unit>> Touch(DeviceId id, CancellationToken cancellationToken);
}

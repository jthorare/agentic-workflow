using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Testing;

/// <summary>Pair codes, paired devices and the remote state in memory. Kept honest by <see cref="PairedDeviceStoreContract"/>.</summary>
/// <param name="clock">Stamps the rows and decides expiry.</param>
public sealed class FakePairedDeviceStore(TimeProvider clock) : IPairedDeviceStore
{
    private readonly Lock _gate = new();
    private readonly List<Code> _codes = [];
    private readonly Dictionary<string, PairedDevice> _byHash = new(StringComparer.Ordinal);
    private readonly Dictionary<DeviceId, PushCategories> _categories = [];
    private readonly Dictionary<DeviceId, (PushAddress Address, DateTimeOffset GivenAt)> _addresses = [];
    private RemoteState _state = RemoteState.Default;
    private int _next;

    /// <summary>The install id this fake answers; a test with two hosts gives each its own.</summary>
    public string Install { get; init; } = "0123456789abcdef0123456789abcdef";

    /// <summary>When set, the on or off state can't be written: SetEnabled answers this error and changes nothing.</summary>
    public Error? FailsToWrite { get; set; }

    /// <summary>Runs when SetEnabled is called: a test sees what was done before the record.</summary>
    public Action? Writing { get; set; }

    /// <summary>When set, FindByToken answers this error.</summary>
    public Error? FailsToFind { get; set; }

    /// <summary>When set, IsLive answers this error.</summary>
    public Error? FailsToCheck { get; set; }

    /// <summary>When set, State answers this error.</summary>
    public Error? FailsToReadState { get; set; }

    /// <summary>Runs after each FindByToken: a test changes the store between the gate's first read and its second.</summary>
    public Action? Found { get; set; }

    /// <inheritdoc/>
    public ValueTask<Result<string>> InstallKey(CancellationToken cancellationToken) => ValueTask.FromResult<Result<string>>(Install);

    /// <inheritdoc/>
    public ValueTask<Result<RemoteState>> State(CancellationToken cancellationToken)
    {
        if (FailsToReadState is { } error)
        {
            return ValueTask.FromResult<Result<RemoteState>>(error);
        }

        lock (_gate)
        {
            return Done(_state);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<RemoteState>> SetEnabled(bool enabled, string actor, CancellationToken cancellationToken)
    {
        Writing?.Invoke();
        if (FailsToWrite is { } error)
        {
            return ValueTask.FromResult<Result<RemoteState>>(error);
        }

        lock (_gate)
        {
            _state = new RemoteState(enabled, clock.GetUtcNow(), actor);
            if (!enabled)
            {
                BurnCodes();
                _categories.Clear();
                foreach (var id in _byHash.Values.Select(static d => d.Id).ToArray())
                {
                    _ = Notifications(id, address: null);
                }
            }

            return Done(_state);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<PairCodeMinted>> Mint(string codeHash, TimeSpan life, string mintedBy, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            BurnCodes();
            _codes.Add(new Code(codeHash, now + life) { MintedBy = mintedBy });
            return Done(new PairCodeMinted(now + life));
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<PairAttempt>> Pair(string codeHash, string tokenHash, string name, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (_codes.FirstOrDefault(c => c.Hash == codeHash && c.Open && c.ExpiresAt > now) is { } right)
            {
                right.ConsumedAt = now;
                var device = new PairedDevice(DeviceId.From("dev_" + (++_next).ToString("x32", CultureInfo.InvariantCulture)), name, now, LastSeenAt: null, RevokedAt: null, RevokedBy: null) { PairedBy = right.MintedBy };
                _byHash[tokenHash] = device;
                return Done(new PairAttempt(device));
            }

            return Done(new PairAttempt(Device: null));   // a wrong code changes nothing
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<bool>> Pairs(string codeHash, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Done(_codes.Exists(c => c.Hash == codeHash && c.Open && c.ExpiresAt > clock.GetUtcNow()));
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<PairedDevice>>> Devices(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Done<IReadOnlyList<PairedDevice>>([.. _byHash.Values.OrderByDescending(static d => d.PairedAt).ThenByDescending(static d => d.Id.Value, StringComparer.Ordinal)]);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<PairedDevice?>> FindByToken(string tokenHash, CancellationToken cancellationToken)
    {
        if (FailsToFind is { } error)
        {
            return ValueTask.FromResult<Result<PairedDevice?>>(error);
        }

        PairedDevice? found;
        lock (_gate)
        {
            found = _byHash.GetValueOrDefault(tokenHash);
        }

        Found?.Invoke();
        return Done(found);
    }

    /// <inheritdoc/>
    public ValueTask<Result<bool>> IsLive(DeviceId id, CancellationToken cancellationToken)
    {
        if (FailsToCheck is { } error)
        {
            return ValueTask.FromResult<Result<bool>>(error);
        }

        lock (_gate)
        {
            return Done(_byHash.Values.Any(d => d.Id == id && d.LiveAt(clock.GetUtcNow())));
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<PairedDevice>> Revoke(DeviceId id, string actor, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_byHash.FirstOrDefault(p => p.Value.Id == id) is not { Key: { } hash, Value: { } device })
            {
                return ValueTask.FromResult<Result<PairedDevice>>(SindriErrors.RemoteDeviceNotFound.With(id.Value));
            }

            BurnCodes();
            if (device.RevokedAt is null)
            {
                device = device with { RevokedAt = clock.GetUtcNow(), RevokedBy = actor, Notifications = false, PushExpired = false };
                _byHash[hash] = device;
                _ = _categories.Remove(id);
                _ = _addresses.Remove(id);
            }

            return Done(device);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Touch(DeviceId id, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_byHash.FirstOrDefault(p => p.Value.Id == id) is { Key: { } hash, Value: { } device } && device.LiveAt(clock.GetUtcNow()))
            {
                _byHash[hash] = device with { LastSeenAt = clock.GetUtcNow() };
            }

            return Done(Unit.Value);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<bool>> SetPushAddress(DeviceId id, string token, string environment, PushCategoryChanges? categories, CancellationToken cancellationToken) =>
        Done(Notifications(id, new PushAddress(token, string.Equals(environment, "sandbox", StringComparison.Ordinal) ? PushEnvironment.Sandbox : PushEnvironment.Production), categories));

    /// <inheritdoc/>
    public ValueTask<Result<bool>> ForgetPushAddress(DeviceId id, CancellationToken cancellationToken) => Done(Notifications(id, address: null));

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<(PairedDevice Device, PushAddress Address)>>> PushTargets(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Done<IReadOnlyList<(PairedDevice Device, PushAddress Address)>>([.. _addresses
                .OrderByDescending(static p => p.Value.GivenAt).ThenByDescending(static p => p.Key.Value, StringComparer.Ordinal)
                .Select(p => (_byHash.Values.Single(d => d.Id == p.Key), p.Value.Address))]);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> ForgetGonePushAddress(string token, DateTimeOffset? goneSince, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            foreach (var id in _addresses.Where(p => p.Value.Address.DeviceToken == token && (goneSince is null || p.Value.GivenAt <= goneSince)).Select(static p => p.Key).ToList())
            {
                _ = Notifications(id, address: null, expired: true);
            }

            return Done(Unit.Value);
        }
    }

    private bool Notifications(DeviceId id, PushAddress? address, PushCategoryChanges? changes = null, bool expired = false)
    {
        lock (_gate)
        {
            if (_byHash.FirstOrDefault(p => p.Value.Id == id) is not { Key: { } hash, Value: { RevokedAt: null } device })
            {
                return false;
            }

            if (address is not null && !_state.Enabled)
            {
                return false;
            }

            _byHash[hash] = device with { Notifications = address is not null, PushExpired = expired };
            if (address is null)
            {
                _ = _addresses.Remove(id);
            }
            else
            {
                var next = Merge(_categories.GetValueOrDefault(id) ?? new PushCategories(), changes);
                _categories[id] = next;
                _addresses[id] = (address with { Categories = next }, clock.GetUtcNow());
            }

            return true;
        }
    }

    private static PushCategories Merge(PushCategories old, PushCategoryChanges? changes) =>
        new(changes?.NeedsYou ?? old.NeedsYou, changes?.PrReady ?? old.PrReady, changes?.MateUpdate ?? old.MateUpdate);

    private static ValueTask<Result<T>> Done<T>(T value) => ValueTask.FromResult<Result<T>>(value);

    private void BurnCodes()
    {
        foreach (var code in _codes.Where(static c => c.Open))
        {
            code.BurnedAt = clock.GetUtcNow();
        }
    }

    private sealed class Code(string hash, DateTimeOffset expiresAt)
    {
        public string Hash { get; } = hash;

        public DateTimeOffset ExpiresAt { get; } = expiresAt;

        public string? MintedBy { get; init; }

        public DateTimeOffset? ConsumedAt { get; set; }

        public DateTimeOffset? BurnedAt { get; set; }

        public bool Open => ConsumedAt is null && BurnedAt is null;
    }
}

using System.Collections.Concurrent;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Platform;

namespace PhoneHost.Testing;

// Everything the iPhone would keep or ask: kept in memory for the life of the process.
internal sealed class Memory(Action<string> say) : ILinkSecrets, ILinkKeys, IPhoneStore, IAppLock, IPhoneSystem, IPhoneNotices, IClipboard, IIdGenerator
{
    // The pictures never change the network.
    public event EventHandler? NetworkChanged
    {
        add { }
        remove { }
    }

    private readonly ConcurrentDictionary<ComputerId, StoredLink> _links = new();
    private readonly ConcurrentDictionary<ComputerId, SoftKey> _keys = new();
    private PhoneData _data = PhoneData.New;

    public bool IsAvailable => true;

    public string Name => "Face ID";

    public bool AsksForLocalNetwork => false;

    public bool HasNetwork => true;

    public bool Uses24HourClock => false;

    public bool DayBeforeMonth => false;

    public bool MoreContrast => false;

    public bool LessMotion => false;

    // The pictures never change a setting.
    public event EventHandler? LookChanged
    {
        add { }
        remove { }
    }

    public void OpenSettings() => say("open-settings");

    public void Announce(string words, bool interrupts) => say($"announce: {words}");

    public void PageChanged() => say("page-changed");

    public Task<bool> Unlock(UnlockMethod method, string reason, CancellationToken cancellationToken)
    {
        say($"owner-check {method}: {reason}");
        return Task.FromResult(true);
    }

    public Task<NoticePermission> Permission() => Task.FromResult(NoticePermission.NotAsked);

    public Task<NoticePermission> Ask()
    {
        say("notices-asked");
        return Task.FromResult(NoticePermission.Allowed);
    }

    public Task<PushAddress?> Address(CancellationToken cancellationToken) => Task.FromResult<PushAddress?>(new PushAddress(new string('a', 64), "sandbox"));

    public PhoneData Load() => _data;

    public void Save(PhoneData data) => _data = data;

    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_links.GetValueOrDefault(computer) ?? StoredLink.Empty);

    public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken)
    {
        _links[computer] = stored;
        say($"saved pin={stored.Pin is not null} credential={stored.Credential is not null} device={stored.Paired?.Device.Value}");
        return ValueTask.CompletedTask;
    }

    public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken)
    {
        _ = _links.TryRemove(computer, out _);
        _ = _keys.TryRemove(computer, out _);
        return ValueTask.CompletedTask;
    }

    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IKeySigner>(_keys.GetOrAdd(computer, static _ => new SoftKey()));

    public Task<bool> SetText(string text, CancellationToken cancellationToken)
    {
        say("copied " + text);
        return Task.FromResult(true);
    }

    public Guid NewId() => RealTime.NewGuid();
}

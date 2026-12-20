using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Xunit;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>The contract every <see cref="IRemoteHostStore"/> honours, run against the in-memory store and the folder on disk.</summary>
public abstract class RemoteHostStoreContract
{
    private static readonly SshHost _box = SshHost.Parse("box").Value;
    private static readonly SshHost _alpha = SshHost.Parse("alpha").Value;
    private static readonly ControlEndpoint _endpoint = new(new Uri("http://127.0.0.1:50001"), 900, 3);

    private static DateTimeOffset Moment => new(2026, 12, 18, 9, 30, 0, TimeSpan.Zero);

    /// <summary>An empty store.</summary>
    /// <returns>The store.</returns>
    protected abstract IRemoteHostStore Create();

    /// <summary>Reads the endpoint published for <paramref name="host"/> without going through the store (the fake's record, the file's bytes).</summary>
    /// <param name="store">The store from <see cref="Create"/>.</param>
    /// <param name="host">The host.</param>
    /// <returns>The endpoint, or null when none is published.</returns>
    protected abstract ControlEndpoint? PublishedOf(IRemoteHostStore store, SshHost host);

    /// <summary>A host nobody saved has no entry.</summary>
    [Fact]
    public void Find_of_an_unknown_host_is_none()
    {
        var found = Create().Find(_box);

        Expect.True(found.IsSuccess && found.Value is null);
    }

    /// <summary>Every member of an entry reads back as saved.</summary>
    [Fact]
    public void A_saved_entry_reads_back_member_for_member()
    {
        var store = Create();
        var entry = new RemoteHostEntry("box", TunnelPhase.Reconnecting, Moment)
        {
            Target = "joi@box.example",
            LocalPort = 50001,
            Device = "dev_1",
            Install = "0123456789abcdef0123456789abcdef",
            PairedAt = Moment.AddMinutes(-5),
            Code = "SND-REMOTE-013",
            Reason = "ssh couldn't reach box",
            Keeper = new ProcessMark(200, Moment.AddHours(-1)),
            HostKey = "ssh-ed25519 SHA256:abc",
        };

        Expect.True(store.Save(entry).IsSuccess);
        var found = store.Find(_box).Value;

        Expect.True(found is not null);
        Expect.Equal(entry, found);
    }

    /// <summary>Saving again replaces the entry.</summary>
    [Fact]
    public void Saving_again_replaces_the_entry()
    {
        var store = Create();
        _ = store.Save(new RemoteHostEntry("box", TunnelPhase.Connecting, Moment));
        _ = store.Save(new RemoteHostEntry("box", TunnelPhase.Connected, Moment.AddSeconds(5)) { LocalPort = 50001 });

        var found = store.Find(_box).Value;

        Expect.Equal(TunnelPhase.Connected, found?.Phase ?? TunnelPhase.Disconnected);
        Expect.Equal(50001, found?.LocalPort ?? 0);
    }

    /// <summary>The list is ordered by host name, whatever the order of the saves.</summary>
    [Fact]
    public void List_is_ordered_by_host_name()
    {
        var store = Create();
        _ = store.Save(new RemoteHostEntry("charlie", TunnelPhase.Disconnected, Moment));
        _ = store.Save(new RemoteHostEntry("alpha", TunnelPhase.Disconnected, Moment));
        _ = store.Save(new RemoteHostEntry("bravo", TunnelPhase.Disconnected, Moment));

        Expect.Sequence(["alpha", "bravo", "charlie"], store.List().Value.Select(static e => e.Host));
    }

    /// <summary>A host has no token until one is saved, then the same text comes back.</summary>
    [Fact]
    public void A_token_is_none_until_saved_then_reads_back_and_a_null_removes_it()
    {
        var store = Create();
        Expect.True(store.Token(_box).Value is null);

        Expect.True(store.SaveToken(_box, new DeviceToken("tok-1")).IsSuccess);

        Expect.Equal("tok-1", store.Token(_box).Value?.Value);
        Expect.True(store.SaveToken(_box, token: null).IsSuccess);
        Expect.True(store.Token(_box).Value is null);
        Expect.True(store.SaveToken(_box, token: null).IsSuccess);
    }

    /// <summary>A published endpoint is readable, a null removes it, and removing what is not there is no error.</summary>
    [Fact]
    public void Publish_shows_the_endpoint_and_null_removes_it()
    {
        var store = Create();
        Expect.True(store.Publish(_box, endpoint: null).IsSuccess);
        _ = store.Save(new RemoteHostEntry("box", TunnelPhase.Connected, Moment));

        Expect.True(store.Publish(_box, _endpoint).IsSuccess);
        Expect.Equal(_endpoint, PublishedOf(store, _box));
        Expect.True(store.Publish(_box, endpoint: null).IsSuccess);

        Expect.True(PublishedOf(store, _box) is null);
        Expect.True(store.Publish(_box, endpoint: null).IsSuccess);
    }

    /// <summary>A hold is given once; while it lasts the next ask gets none; after it is disposed the host can be held again.</summary>
    [Fact]
    public void Hold_is_given_once_until_it_is_disposed()
    {
        var store = Create();

        var first = store.Hold(_box).Value;
        var second = store.Hold(_box).Value;
        var other = store.Hold(_alpha).Value;

        Expect.True(first is not null);
        Expect.True(second is null);
        Expect.True(other is not null);
        first?.Dispose();
        var again = store.Hold(_box).Value;
        Expect.True(again is not null);
        again?.Dispose();
        other?.Dispose();
    }

    /// <summary>Forget takes away the entry, the token and the published record of that host only, and a host never seen is no error.</summary>
    [Fact]
    public void Forget_removes_the_entry_the_token_and_the_published_record()
    {
        var store = Create();
        _ = store.Save(new RemoteHostEntry("box", TunnelPhase.Connected, Moment));
        _ = store.Save(new RemoteHostEntry("alpha", TunnelPhase.Connected, Moment));
        _ = store.SaveToken(_box, new DeviceToken("tok-1"));
        _ = store.Publish(_box, _endpoint);

        Expect.True(store.Forget(_box).IsSuccess);

        Expect.True(store.Find(_box).Value is null);
        Expect.True(store.Token(_box).Value is null);
        Expect.True(PublishedOf(store, _box) is null);
        Expect.True(store.Find(_alpha).Value is not null);
        Expect.True(store.Forget(SshHost.Parse("never-seen").Value).IsSuccess);
    }

    /// <summary>An entry whose host name fails the host gate is an error result, never a throw and never a folder named by it.</summary>
    [Fact]
    public void Saving_an_entry_with_an_invalid_host_is_an_error_not_a_throw()
    {
        var saved = Create().Save(new RemoteHostEntry("../escape", TunnelPhase.Disconnected, Moment));

        Expect.True(saved.IsError);
    }
}

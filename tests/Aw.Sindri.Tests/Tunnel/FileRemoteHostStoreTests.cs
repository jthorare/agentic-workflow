using System.Text.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Tunnel;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The hosts folder on disk: owner-only files, a token that stays out of host.json, a lock between two keepers, and a damaged entry that reads as none.</summary>
[Trait("Lane", "integration")]
public sealed class FileRemoteHostStoreTests : IDisposable
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private static readonly SshHost _box = SshHost.Parse("box").Value;

    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private string HostsDirectory => Path.Combine(_home.Path, "remote", "hosts");

    private string BoxFolder => Path.Combine(HostsDirectory, "box");

    [Fact]
    public void The_host_folder_is_mode_700_and_the_token_file_600()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        _ = Store().SaveToken(_box, new DeviceToken("tok-1"));

        Assert.Equal(OwnerFolder, File.GetUnixFileMode(BoxFolder));
        Assert.Equal(OwnerFile, File.GetUnixFileMode(Path.Combine(BoxFolder, "device.token")));
    }

    [Fact]
    public void The_entry_file_and_the_control_file_are_mode_600()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var store = Store();
        _ = store.Save(Entry());
        _ = store.Publish(_box, new ControlEndpoint(new Uri("http://127.0.0.1:50001"), 900, 3));

        Assert.Equal(OwnerFile, File.GetUnixFileMode(Path.Combine(BoxFolder, "host.json")));
        Assert.Equal(OwnerFile, File.GetUnixFileMode(Path.Combine(BoxFolder, "control.json")));
    }

    [Fact]
    public void The_token_file_holds_the_token_and_a_newline_and_host_json_never_holds_it()
    {
        var store = Store();
        _ = store.Save(Entry());
        _ = store.SaveToken(_box, new DeviceToken("tok-secret-1"));
        _ = store.Save(Entry() with { Device = "dev_1" });

        Assert.Equal("tok-secret-1\n", File.ReadAllText(Path.Combine(BoxFolder, "device.token")));
        Assert.DoesNotContain("tok-secret-1", File.ReadAllText(Path.Combine(BoxFolder, "host.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_store_on_the_same_folder_cannot_hold_a_host_while_the_first_does()
    {
        var (first, second) = (Store(), Store());

        using (var held = first.Hold(_box).Value)
        {
            Assert.NotNull(held);
            Assert.Null(second.Hold(_box).Value);
        }

        using var after = second.Hold(_box).Value;
        Assert.NotNull(after);
    }

    [Fact]
    public void A_damaged_host_json_reads_as_no_entry_and_the_list_skips_it()
    {
        var store = Store();
        _ = store.Save(Entry());
        _ = store.Save(new RemoteHostEntry("alpha", TunnelPhase.Disconnected, default));
        File.WriteAllText(Path.Combine(BoxFolder, "host.json"), "{\"host\": ");

        Assert.Null(store.Find(_box).Value);
        Assert.Equal("alpha", Assert.Single(store.List().Value).Host);
    }

    [Fact]
    public void The_control_file_is_read_by_a_plain_json_reader_as_url_pid_and_epoch()
    {
        _ = Store().Publish(_box, new ControlEndpoint(new Uri("http://127.0.0.1:50001"), 900, 3));

        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(BoxFolder, "control.json")));
        var root = document.RootElement;

        Assert.StartsWith("http://127.0.0.1:50001", root.GetProperty("url").GetString(), StringComparison.Ordinal);
        Assert.Equal(900, root.GetProperty("pid").GetInt32());
        Assert.Equal(3L, root.GetProperty("epoch").GetInt64());
    }

    private static RemoteHostEntry Entry() => new("box", TunnelPhase.Connected, new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero)) { Target = "joi@box.example", LocalPort = 50001 };

    private FileRemoteHostStore Store() => new(new TunnelSettings(HostsDirectory, SshConfig: null, UserSshDirectory: Path.Combine(_home.Path, ".ssh")));

    [Fact]
    public void Forget_under_the_lock_removes_the_entry_and_the_token_and_never_the_lock_file()
    {
        var store = Store();
        _ = store.SaveToken(_box, new DeviceToken("tok-1"));
        using var hold = store.Hold(_box).Value;

        _ = store.Forget(_box);

        // why: a connect that opened the lock file a moment ago would lock a deleted file while the next one locks a new file: two keepers
        Assert.Equal("keeper.lock", Path.GetFileName(Assert.Single(Directory.EnumerateFiles(BoxFolder))));
        Assert.Null(store.Hold(_box).Value);
        Assert.Empty(store.List().Value);
    }
}

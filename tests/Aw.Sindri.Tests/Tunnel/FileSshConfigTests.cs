using Aw.Sindri.Infrastructure.Tunnel;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The ssh config on disk as the suggestion source: Include files, cycles, a missing file, and the config the settings name instead.</summary>
[Trait("Lane", "integration")]
public sealed class FileSshConfigTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private string Ssh => Path.Combine(_home.Path, ".ssh");

    [Fact]
    public void Two_hosts_and_an_Include_relative_to_the_ssh_folder_give_the_files_own_aliases_then_the_included_ones_in_name_order()
    {
        Write("config", "Host first\nInclude conf.d/*.conf\nHost last\n");
        Write("conf.d/a.conf", "Host from-a\n");
        Write("conf.d/b.conf", "Host from-b\n");

        Assert.Equal(["first", "last", "from-a", "from-b"], Config().Aliases());
    }

    [Fact]
    public void A_file_that_includes_the_main_config_ends_and_each_alias_comes_once()
    {
        Write("config", "Host main\nInclude cycle.conf\n");
        Write("cycle.conf", "Host loop\nInclude config\n");

        Assert.Equal(["main", "loop"], Config().Aliases());
    }

    [Fact]
    public void A_missing_config_gives_no_aliases()
    {
        Assert.Empty(Config().Aliases());
    }

    [Fact]
    public void A_host_named_twice_is_listed_once()
    {
        Write("config", "Host dup\nHost dup other\n");

        Assert.Equal(["dup", "other"], Config().Aliases());
    }

    [Fact]
    public void A_config_named_in_the_settings_is_read_instead_of_the_one_in_the_ssh_folder()
    {
        Write("config", "Host default-one\n");
        var named = Path.Combine(_home.Path, "named.config");
        File.WriteAllText(named, "Host named-one\n");

        var aliases = new FileSshConfig(new TunnelSettings(Path.Combine(_home.Path, "hosts"), named, Ssh)).Aliases();

        Assert.Equal(["named-one"], aliases);
    }

    private FileSshConfig Config() => new(new TunnelSettings(Path.Combine(_home.Path, "hosts"), SshConfig: null, UserSshDirectory: Ssh));

    private void Write(string name, string text)
    {
        var path = Path.Combine(Ssh, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

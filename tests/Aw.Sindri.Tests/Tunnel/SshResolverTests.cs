using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Tunnel;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>'ssh -G' as 'sindri remote connect' runs it: the arguments, the answer, and what the person reads when it fails.</summary>
public sealed class SshResolverTests
{
    private static readonly SshHost _box = SshHost.Parse("box").Value;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Resolve_reads_the_user_the_name_and_the_port_and_stops_options_before_the_host()
    {
        var runner = new FakeToolRunner(Exited(0, "user joi\nhostname 192.0.2.7\nport 2222\n"));

        var resolved = await Resolve(runner, config: null);

        Assert.Equal(new SshResolved("192.0.2.7", "joi", 2222), resolved.Value);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("ssh", call.FileName);
        Assert.Equal(["-o", "BatchMode=yes", "-o", "RemoteCommand=none", "-G", "--", "box"], call.Arguments);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_config_file_comes_first_as_F()
    {
        var runner = new FakeToolRunner(Exited(0, "hostname box\n"));

        _ = await Resolve(runner, "/tmp/scratch config");

        var arguments = Assert.Single(runner.Calls).Arguments;
        Assert.Equal(("-F", "/tmp/scratch config"), (arguments[0], arguments[1]));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_machine_without_ssh_is_ssh_missing() =>
        Assert.Equal(SindriErrors.SshMissing.Code, (await Resolve(new FakeToolRunner(new ToolRun(ToolOutcome.Missing, 0, string.Empty, string.Empty)), config: null)).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_ssh_quotes_only_its_last_line_cleaned()
    {
        var failed = await Resolve(new FakeToolRunner(new ToolRun(ToolOutcome.Exited, 255, string.Empty, "noise\n\u001b[31mBad port '0'\n")), config: null);

        Assert.Equal(SindriErrors.SshUnreachable.Code, failed.Error.Code);
        Assert.Contains("Bad port '0'", failed.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("noise", failed.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', failed.Error.Message);
    }

    private static ToolRun Exited(int code, string output) => new(ToolOutcome.Exited, code, output, string.Empty);

    private static async Task<Result<SshResolved>> Resolve(FakeToolRunner runner, string? config) =>
        await new SshResolver(runner, new TunnelSettings("/unused/hosts", config, "/unused/.ssh")).Resolve(_box, Token);
}

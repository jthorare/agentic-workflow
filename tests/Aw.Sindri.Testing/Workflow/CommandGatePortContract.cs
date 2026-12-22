using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>The contract every <see cref="ICommandGatePort"/> honours: the exit code and standard output come back, a missing folder or program is an error and not an exit code.</summary>
public abstract class CommandGatePortContract
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates the port under test.</summary>
    /// <returns>The port.</returns>
    protected abstract ICommandGatePort CreateContractPort();

    [Fact]
    public async Task Contract_the_exit_code_and_the_output_come_back()
    {
        var port = CreateContractPort();
        var cwd = Path.GetTempPath();

        var ok = await port.Run(new CommandGateAsk(["true"], cwd, _timeout), Token);
        var bad = await port.Run(new CommandGateAsk(["false"], cwd, _timeout), Token);
        var said = await port.Run(new CommandGateAsk(["echo", "hello"], cwd, _timeout), Token);

        Expect.True(ok.IsSuccess);
        Expect.Equal(0, ok.Value.ExitCode);
        Expect.True(bad.IsSuccess);
        Expect.True(bad.Value.ExitCode != 0);
        Expect.Equal("hello", said.Value.Stdout.Trim());
    }

    [Fact]
    public async Task Contract_a_missing_folder_or_program_is_an_error_and_not_an_exit_code()
    {
        var port = CreateContractPort();

        var folder = await port.Run(new CommandGateAsk(["true"], Path.Combine(Path.GetTempPath(), "aw-no-such-folder-" + RealTime.NewGuid().ToString("N")), _timeout), Token);
        var program = await port.Run(new CommandGateAsk(["aw-no-such-program-xyz"], Path.GetTempPath(), _timeout), Token);

        Expect.True(folder.IsError);
        Expect.Equal(SindriErrors.GraphBlockFailed.Code, folder.Error.Code);
        Expect.True(program.IsError);
    }
}

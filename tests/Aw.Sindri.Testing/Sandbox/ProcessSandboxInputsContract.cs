using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox.Plan;
using Xunit;

namespace Aw.Sindri.Testing.Sandbox;

/// <summary>The contract every <see cref="IProcessSandboxInputs"/> honours: each process gets a run area and a socket folder of its own, and the same id always gets the same ones.</summary>
public abstract class ProcessSandboxInputsContract
{
    private static readonly LaunchId _one = LaunchId.From("LCH-0123456789abcdef0123456789abcdef");
    private static readonly LaunchId _two = LaunchId.From("LCH-fedcba9876543210fedcba9876543210");

    /// <summary>The inputs, with a control plane that runs.</summary>
    /// <returns>The inputs.</returns>
    protected abstract IProcessSandboxInputs Create();

    /// <summary>Two processes share no folder.</summary>
    [Fact]
    public void Two_processes_share_neither_a_run_area_nor_a_socket_folder()
    {
        var inputs = Create();

        Expect.True(inputs.RunAreaFor(_one) != inputs.RunAreaFor(_two));
        Expect.True(inputs.NetFor(_one).NetDir != inputs.NetFor(_two).NetDir);
    }

    /// <summary>The plan and the clean-up after it name the same folders.</summary>
    [Fact]
    public void One_process_gets_the_same_absolute_folders_each_time()
    {
        var inputs = Create();

        Expect.Equal(inputs.RunAreaFor(_one), inputs.RunAreaFor(_one));
        Expect.Equal(inputs.NetFor(_one), inputs.NetFor(_one));
        Expect.True(Path.IsPathRooted(inputs.RunAreaFor(_one)));
        Expect.True(Path.IsPathRooted(inputs.NetFor(_one).NetDir));
    }

    /// <summary>A sandboxed process reaches the control plane and the proxy by these ports.</summary>
    [Fact]
    public void The_network_names_the_control_plane_and_the_proxy()
    {
        var net = Create().NetFor(_one);

        Expect.True(net.SindriPort > 0);
        Expect.True(net.ProxyPort > 0);
        Expect.True(net.ProxyPort != net.SindriPort);
    }
}

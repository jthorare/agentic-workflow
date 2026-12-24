using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Control;

[Lane(TestLane.Unit)]
public sealed class ServePriorityDoctorChecksTests
{
    private readonly InMemoryEndpointFile _endpoint = new();
    private readonly FakeControlPlaneLauncher _launcher = new();

    [Fact]
    public async Task A_serve_in_the_background_class_is_a_warning_that_names_the_restart()
    {
        await Record(4321);
        _ = _launcher.Background.Add(4321);

        var row = Assert.Single(await Rows());

        Assert.Equal(("serve:priority", CheckState.Warn), (row.Name, row.State));
        Assert.Contains("sindri restart", row.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_serve_at_normal_priority_and_no_serve_at_all_print_no_line()
    {
        Assert.Empty(await Rows());

        await Record(4321);

        Assert.Empty(await Rows());
    }

    private async Task Record(int pid) =>
        _ = await _endpoint.Write(new ControlEndpoint(new Uri("http://127.0.0.1:1"), pid, 1), TestContext.Current.CancellationToken);

    private ValueTask<IReadOnlyList<DoctorCheck>> Rows() => new ServePriorityDoctorChecks(_endpoint, _launcher).Run(TestContext.Current.CancellationToken);
}

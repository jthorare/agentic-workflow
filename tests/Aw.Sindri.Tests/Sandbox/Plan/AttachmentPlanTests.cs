using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>Issue 6083: a launch's sandbox shows its own attachment folder and, through the mask over Sindri's home, no other.</summary>
[Lane(TestLane.Unit)]
public sealed class AttachmentPlanTests
{
    private const string Root = Req.SindriHome + "/attachments";

    [Fact]
    public void Sandboxed_agent_cannot_read_the_files_of_another_card()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.PassThrough, Req.WriteScope with { Attachments = Root + "/crd-a" });

        var mounts = plan.Value.Mounts.ToList();
        var shown = Assert.Single(mounts, static m => m.Path.StartsWith(Root, StringComparison.Ordinal));
        Assert.Equal((Root + "/crd-a", PlanMountKind.ReadOnly), (shown.Path, shown.Kind));
        Assert.True(mounts.FindIndex(static m => m.Kind == PlanMountKind.Tmpfs && string.Equals(m.Path, Req.SindriHome, StringComparison.Ordinal)) < mounts.IndexOf(shown), "the folder goes above the mask over Sindri's home");
    }

    [Fact]
    public void A_launch_with_no_folder_shows_none()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.PassThrough, Req.WriteScope);

        Assert.DoesNotContain(plan.Value.Mounts, static m => m.Path.StartsWith(Root, StringComparison.Ordinal));
    }
}

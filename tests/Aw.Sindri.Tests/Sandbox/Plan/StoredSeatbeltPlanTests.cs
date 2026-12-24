using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>A Seatbelt plan read back from 'sandbox-plan.json', which 'sandbox exec' builds its profile from, renders what the step's own plan renders (#6170).</summary>
public sealed class StoredSeatbeltPlanTests
{
    private static SandboxPlan Step()
    {
        var result = SandboxPlanner.Build(SandboxMechanism.Seatbelt, Req.WriteScope);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static SandboxPlan Read(byte[] bytes) => AwJson.Deserialize<SandboxPlan>(bytes, SandboxFilesJson.Options).Value;

    private static SandboxPlan Stored(SandboxPlan plan) => Read(AwJson.Serialize(plan, SandboxFilesJson.Options));

    private static string Render(SandboxPlan plan) => SeatbeltProfile.Render(plan, Req.RunArea);

    private static string Exec(SandboxPlan plan) =>
        Render(plan.ForExec(LaunchId.From("LCH-" + new string('e', 32)), Req.RunArea + "-exec", "/run/user/1000/aw-net/eeeeeeeeeeee").Value);

    [Fact, Trait("Lane", "unit")]
    public void A_stored_plan_renders_the_steps_own_profile() => Assert.Equal(Render(Step()), Render(Stored(Step())));

    [Fact, Trait("Lane", "unit")]
    public void Exec_from_the_stored_plan_renders_what_it_renders_from_the_steps_plan() => Assert.Equal(Exec(Step()), Exec(Stored(Step())));

    [Fact, Trait("Lane", "unit")]
    public void Exec_looks_at_the_same_folders_as_the_step_and_opens_nothing_the_step_did_not()
    {
        var step = Render(Step()).Split('\n').ToHashSet(StringComparer.Ordinal);
        var exec = Exec(Stored(Step())).Replace(Req.RunArea + "-exec", Req.RunArea, StringComparison.Ordinal).Replace("aw-eeeeeeee", "aw-aaaaaaaa", StringComparison.Ordinal).Split('\n');

        Assert.All(step.Where(static l => l.StartsWith("(allow file-read-metadata", StringComparison.Ordinal)), line => Assert.Contains(line, exec, StringComparer.Ordinal));
        Assert.All(
            exec.Where(static l => l.StartsWith("(allow ", StringComparison.Ordinal)),
            line => Assert.True(step.Contains(line) || step.Contains(line.Replace("(allow file-read* ", "(allow file-read* file-write* ", StringComparison.Ordinal)), line));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_plan_stored_before_the_field_still_reads_and_opens_nothing_more()
    {
        var json = JsonNode.Parse(AwJson.Serialize(Step(), SandboxFilesJson.Options))!;
        foreach (var mount in json["mounts"]!.AsArray())
        {
            _ = mount!.AsObject().Remove("resolveRealPath");
        }

        var old = Render(Read(Encoding.UTF8.GetBytes(json.ToJsonString())));

        var step = Render(Step()).Split('\n').ToHashSet(StringComparer.Ordinal);
        Assert.All(old.Split('\n'), line => Assert.Contains(line, step));
    }
}

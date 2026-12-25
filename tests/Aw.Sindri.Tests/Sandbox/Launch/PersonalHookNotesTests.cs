using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Aw.Sindri.Testing.Sandbox;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>The launch's note for a personal hook the session can't run (#6182): the plan the owner can show names the program, once.</summary>
public sealed class PersonalHookNotesTests : IDisposable
{
    private readonly string _config = Directory.CreateTempSubdirectory("aw-hook-notes-").FullName;

    public void Dispose() => Directory.Delete(_config, recursive: true);

    [Fact, Trait("Lane", "unit")]
    public void The_plan_names_a_missing_program_once()
    {
        File.WriteAllText(
            _config + "/settings.json",
            DroppedHooks.WithoutDroppedHooks("""{ "hooks": { "PostToolUse": [ { "hooks": [ { "type": "command", "command": "aw-no-such-program hook attention" }, { "type": "command", "command": "aw-no-such-program other" } ] } ] } }""")!);
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, SandboxRequests.WriteScope).Value;
        var request = SandboxRequests.WriteScope with
        {
            Login = SandboxRequests.WriteScope.Login! with
            {
                Mounts = [new LoginMount(_config, "/session/.claude-run", MountMode.ReadWrite)],
                Environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["CLAUDE_CONFIG_DIR"] = "/session/.claude-run" },
            },
        };

        var named = SandboxLaunch.NamingPersonalHooks(request, plan);

        var note = Assert.Single(named.Hooks.Notes.Except(plan.Hooks.Notes, StringComparer.Ordinal));
        Assert.Contains("'aw-no-such-program'", note, StringComparison.Ordinal);
        Assert.Contains("Note: " + note, SandboxPlanRenderer.Show(named), StringComparison.Ordinal);
    }
}

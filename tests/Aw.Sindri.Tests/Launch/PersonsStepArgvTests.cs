using Aw.Kernel.Testing;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A person who brings a step's agent back sits at its interactive form, with the step's settings.</summary>
[Lane(TestLane.Unit)]
public sealed class PersonsStepArgvTests
{
    private static readonly SessionId _session = SessionId.From("5e55e55e-0000-4000-8000-000000000001");
    private static readonly StepArgs _step = new(Model: null, new StepPolicy([], StepPermissionMode.Default, "/r/w"), new StepRef("build", "run_agent"), "brief");

    [Fact]
    public void Cursor_is_resumed_without_its_print_mode()
    {
        var argv = Build(AgentEntries.Cursor with { PolicyForm = PolicyForm.CursorConfig });

        Assert.DoesNotContain("-p", argv, StringComparer.Ordinal);
        Assert.Contains("--yolo", argv, StringComparer.Ordinal);
        Assert.Contains("--workspace", argv, StringComparer.Ordinal);
    }

    [Fact]
    public void Antigravity_is_resumed_with_its_settings_and_without_print()
    {
        var argv = Build(AgentEntries.Antigravity with { PolicyForm = PolicyForm.Antigravity, Resume = ["{bin}", "--conversation", "{sessionId}"] });

        Assert.Contains("--settings", argv, StringComparer.Ordinal);
        Assert.Equal(["--conversation", _session.Value], argv.TakeLast(2), StringComparer.Ordinal);
        Assert.DoesNotContain("--print", argv, StringComparer.Ordinal);
    }

    private static List<string> Build(AgentEntry entry)
    {
        var built = ArgvBuilder.Build(entry, LaunchMode.Resume, new ArgvInputs(A.FirstItemId, "/r/w", "s", "seed", _session, McpConfigPath: null, _step, PolicyFilePath: null) { ByPerson = true });

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        return [.. built.Value];
    }
}

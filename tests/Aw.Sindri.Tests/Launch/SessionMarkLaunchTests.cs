using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A tmux server keeps the environment of whoever started it, also over a Sindri update: an agent's script drops another session's marks (issue 6944).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SessionMarkLaunchTests : IDisposable
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(15);
    private readonly PrivateTmux _tmux = new();

    public void Dispose() => _tmux.Dispose();

    [Fact]
    public async Task An_agent_gets_none_of_the_marks_of_the_session_that_started_the_server()
    {
        string[] marks = ["CLAUDECODE", "CLAUDE_CODE_SESSION_ID", "CLAUDE_CODE_CHILD_SESSION", "CLAUDE_PLUGIN_ROOT", "CLAUDE_EFFORT", "CLAUDE_CODE_SUBAGENT_MODEL", "CODEX_THREAD_ID", "AW_SINDRI_LAUNCH_SECRET", "AW_SINDRI_PR_REF", "AW_META_LANE"];
        string[] persons = ["CLAUDE_CONFIG_DIR", "ANTHROPIC_BASE_URL", "CLAUDE_CODE_USE_BEDROCK", "AW_SESSION_HEAVY_SLOTS"];

        var seen = await AgentOfAServerWith([.. marks, .. persons]);

        Expect.Sequence([], [.. marks.Where(seen.ContainsKey)]);
        Expect.Sequence(persons, [.. persons.Where(seen.ContainsKey)]);
        Expect.Equal("this-launch", seen["AW_SINDRI_LAUNCH_SECRET_FILE"]);
    }

    [Fact]
    public async Task A_server_no_Claude_session_started_keeps_what_a_person_exported()
    {
        string[] persons = ["CLAUDE_EFFORT", "CLAUDE_CODE_SUBAGENT_MODEL"];

        var seen = await AgentOfAServerWith(persons);

        Expect.Sequence(persons, [.. persons.Where(seen.ContainsKey)]);
    }

    // the server's global environment holds these names, and no CLAUDECODE unless it is one of them
    private async Task<Dictionary<string, string>> AgentOfAServerWith(string[] names)
    {
        var host = new TmuxSessionHost(_tmux.Options);
        var first = new HostSession("sindri-marksrv1", _tmux.Scratch, ["sleep", "60"], new Dictionary<string, string>(StringComparer.Ordinal));
        Expect.True((await host.Start(first, _deadline, CancellationToken.None)).IsSuccess);
        _ = _tmux.Run("set-environment", "-g", "-u", "CLAUDECODE");
        foreach (var name in names.Append("AW_SINDRI_LAUNCH_SECRET_FILE"))
        {
            _ = _tmux.Run("set-environment", "-g", name, "of-the-server");
        }

        var marker = Path.Combine(_tmux.Scratch, "env.txt");
        var own = new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET_FILE"] = "this-launch" };
        var agent = new HostSession("sindri-markagt1", _tmux.Scratch, ["sh", "-c", $"env > '{marker}.part'; mv '{marker}.part' '{marker}'; sleep 60"], own);
        Expect.True((await host.Start(agent, _deadline, CancellationToken.None)).IsSuccess);
        for (var i = 0; i < 1000 && !File.Exists(marker); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        return (await File.ReadAllLinesAsync(marker, TestContext.Current.CancellationToken))
            .Select(static line => line.Split('=', 2))
            .Where(static pair => pair.Length == 2)
            .ToDictionary(static pair => pair[0], static pair => pair[1], StringComparer.Ordinal);
    }
}

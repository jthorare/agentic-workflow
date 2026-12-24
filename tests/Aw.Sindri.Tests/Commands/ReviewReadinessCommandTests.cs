using System.Text.Json;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// 'sindri review readiness &lt;link&gt; [--json]' as Program runs it (issue 5222, PR 2): in process over a fake forge and the real
/// file stores in a temp home, with no control plane. Exit 0 ready, 1 held (each hold on its own line with who acts next), 2 error.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class ReviewReadinessCommandTests : IDisposable
{
    private const string Link = "https://github.com/acme/widgets/pull/7";
    private static readonly string _head = new('a', 40);
    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;
    private readonly FakePullRequests _pulls = new(["github.com"]);

    public ReviewReadinessCommandTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
        _ = _pulls.Add(new PullRepo("github.com", "acme", "widgets"), 7, "feature", _head);
        _pulls.Observations[Link] = new ObservedPull(
            new ObservedPullTarget(4242, Link, 7, "main", new string('b', 40), new string('c', 40), _head, Open: true, Draft: true, Mergeable: true),
            Complete: true,
            [],
            [11, 12],
            [],
            [],
            [new ObservedPullCheck("build", IsStatus: false, 15368, "success")],
            new ObservedPullPolicy(Known: true, [new ObservedPullRequirement("build", 15368)]),
            "obs-1");
    }

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _home.Dispose();
    }

    private string? Environment(string name) => name switch { "AW_SINDRI_HOME" => _home.Path, _ => null };

    private Task<int> Run(params string[] args) =>
        CommandTable.Run(args, Environment, TimeProvider.System, services => services.AddSingleton<IPullRequests>(_pulls));

    [Fact, Trait("Lane", "integration")]
    public async Task A_held_pull_request_exits_1_and_names_each_hold_with_who_acts_next()
    {
        var code = await Run("review", "readiness", Link);

        Assert.Equal(1, code);
        var text = _out.ToString();
        Assert.StartsWith("held: " + Link + " at aaaaaaaaaaaa, policy revision 0\n", text, StringComparison.Ordinal);
        Assert.Contains("THREADS-UNRESOLVED (author): resolve every open review thread. Seen: 2 open review threads\n", text, StringComparison.Ordinal);
        Assert.Contains("BOT-POLICY-UNCONFIGURED (owner): ", text, StringComparison.Ordinal);
        Assert.EndsWith("recorded: new\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain(_pulls.Calls, c => c is not ("Observe" or "Files"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_same_input_twice_is_recorded_once_and_json_carries_the_decision()
    {
        _ = await Run("review", "readiness", Link);
        _out.GetStringBuilder().Clear();

        var code = await Run("review", "readiness", Link, "--json");

        Assert.Equal(1, code);
        using var json = JsonDocument.Parse(_out.ToString());
        Assert.False(json.RootElement.GetProperty("recorded").GetBoolean());
        var decision = json.RootElement.GetProperty("decision");
        Assert.False(decision.GetProperty("ready").GetBoolean());
        Assert.Equal(4242, decision.GetProperty("repoId").GetInt64());
        Assert.Contains(decision.GetProperty("holds").EnumerateArray(), h => h.GetProperty("code").GetString() == "THREADS-UNRESOLVED");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_link_the_forge_cannot_read_and_bad_arguments_exit_2()
    {
        Assert.Equal(2, await Run("review", "readiness", "https://github.com/acme/widgets/pull/8"));
        Assert.Equal(2, await Run("review", "readiness"));
        Assert.Equal(2, await Run("review", "readiness", Link, "--bogus"));
        Assert.Contains("review readiness <link> [--json]", _error.ToString(), StringComparison.Ordinal);
    }
}

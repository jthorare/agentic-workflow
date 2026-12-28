using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The Mate's Rex session belongs to one Sindri home (issue 5954): a Sindri finds, starts and stops only the session with its own label.</summary>
public sealed class RexMateHostTests : IDisposable
{
    private const string Sessions = """{"sessions":[{"session_id":"session:01a2951f-49fe-7887-b000-c1ea7b801a23","label":"sindri-mate"},{"session_id":"session:01a2951f-49fe-7887-b000-c1ea7b801a24","label":"sindri-mate-0a1b2c3d"}]}""";
    private const string Blocks = """{"blocks":[{"block_id":"block:01a2951f-49fe-79e7-84b0-b9300f3a87e0","placement":"placed"}]}""";
    private readonly string _bin = Directory.CreateTempSubdirectory("aw-rex-mate-bin").FullName;
    private readonly FakeToolRunner _runner = new(static (_, arguments) => new ToolRun(ToolOutcome.Exited, 0, Answer(arguments)));

    public RexMateHostTests()
    {
        File.WriteAllText(Path.Combine(_bin, "rex"), string.Empty);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_bin, recursive: true);

    private RexMateHost Host(string? label) => new(_runner, name => name == "PATH" ? _bin : null, systemFolders: [], label);   // no system folder, so a rex installed on this box can't answer

    private static string Answer(IReadOnlyList<string> arguments) => arguments switch
    {
        [.., "version"] => "rex 1.0.2",
        [.., "ls", "--json"] => Sessions,
        [.., "block", "ls", "-s", _, "--json"] => Blocks,
        _ => string.Empty,
    };

    private string[] Asked() => [.. _runner.Calls.Select(static c => string.Join(' ', c.Arguments.Skip(3)))];

    [Fact, Trait("Lane", "integration")]
    public async Task The_default_home_finds_the_session_with_the_plain_label()
    {
        var found = await Host(label: null).Find(Token);

        Assert.Equal("session:01a2951f-49fe-7887-b000-c1ea7b801a23", found?.Session);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Another_home_finds_only_its_own_session_and_never_the_default_homes()
    {
        var found = await Host("sindri-mate-0a1b2c3d").Find(Token);
        var none = await Host("sindri-mate-ffffffff").Find(Token);

        Assert.Equal("session:01a2951f-49fe-7887-b000-c1ea7b801a24", found?.Session);
        Assert.Null(none);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Another_home_stops_only_its_own_session_and_starts_one_under_its_own_label()
    {
        _ = await Host("sindri-mate-0a1b2c3d").Start("/tmp/home/mate", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal), Token);

        var asked = Asked();
        Assert.Contains("kill session:01a2951f-49fe-7887-b000-c1ea7b801a24", asked, StringComparer.Ordinal);
        Assert.DoesNotContain("kill session:01a2951f-49fe-7887-b000-c1ea7b801a23", asked, StringComparer.Ordinal);
        Assert.Contains("new sindri-mate-0a1b2c3d --json --cwd /tmp/home/mate -- claude", asked, StringComparer.Ordinal);
    }
}

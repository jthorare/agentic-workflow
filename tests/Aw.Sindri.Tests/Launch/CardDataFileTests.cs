using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The file beside a column's skill line that holds the card's title and notes (issue 6782).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class CardDataFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-card-data-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Worktree()
    {
        var path = Path.Combine(_root, "worktree");
        _ = Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, ".git"), "gitdir: elsewhere\n");
        return path;
    }

    [Fact]
    public async Task The_card_file_is_always_written_new()
    {
        var worktree = Worktree();
        var other = Path.Combine(_root, "other.txt");
        await File.WriteAllTextAsync(other, "untouched", Token);
        var path = Path.Combine(worktree, CardDataFile.Name);
        _ = File.CreateSymbolicLink(path, other);

        var refused = await CardDataFile.Write(worktree, "the card", Token);

        Assert.Null(refused);
        Assert.Equal("untouched", await File.ReadAllTextAsync(other, Token));
        Assert.Null(new FileInfo(path).LinkTarget);
        Assert.Equal("the card\n", await File.ReadAllTextAsync(path, Token));
    }

    [Fact]
    public async Task The_card_file_is_written_into_the_worktree_itself_only()
    {
        var worktree = Worktree();
        var link = Path.Combine(_root, "link");
        _ = Directory.CreateSymbolicLink(link, worktree);

        var linked = await CardDataFile.Write(link, "the card", Token);
        var plain = await CardDataFile.Write(_root, "the card", Token);

        Assert.NotNull(linked);
        Assert.NotNull(plain);
        Assert.False(File.Exists(Path.Combine(worktree, CardDataFile.Name)));
        Assert.False(File.Exists(Path.Combine(_root, CardDataFile.Name)));
    }

    [Theory]
    [InlineData("claude-code", "/prChampion 42")]
    [InlineData("codex", "$prChampion 42")]
    [InlineData("antigravity", "/prChampion 42")]
    public async Task Every_skill_agent_gets_the_card_file_and_its_instructions(string agent, string opening)
    {
        using var repo = await TempGitRepo.Create();
        var worktree = Path.Combine(_root, "wt-" + agent);
        _ = await repo.Git("worktree", "add", "--detach", worktree);
        var home = Path.Combine(_root, "home-" + agent);
        _ = Directory.CreateDirectory(home);
        var host = new FakeSessionHost();
        var catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity with { Open = ["{bin}", "--prompt-interactive", "{seed}"] }]);
        var launcher = new Launcher(new LauncherParts(catalog, _ => host, new FakeTerminalViewer(), new LauncherOptions(home), new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        });
        var request = A.LaunchRequest().WithAgent(AgentId.From(agent)).InDirectory(repo.Path).InWorktree(worktree).Build() with
        {
            Opening = opening,
            CardFile = "Card title and notes",
            Instructions = "Follow the repo rules.",
        };

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));
        var argv = Assert.Single(host.Started).Argv;
        var file = Path.Combine(worktree, CardDataFile.Name);

        var exclude = (await repo.Git("rev-parse", "--git-path", "info/exclude")).Trim();
        Assert.Equal("Card title and notes\n", await File.ReadAllTextAsync(file, Token));
        Assert.Contains(CardDataFile.Name, await File.ReadAllTextAsync(Path.IsPathRooted(exclude) ? exclude : Path.Combine(repo.Path, exclude), Token), StringComparison.Ordinal);
        AssertPrompt(agent, opening, file, argv);
    }

    private static void AssertPrompt(string agent, string opening, string file, IReadOnlyList<string> argv)
    {
        if (string.Equals(agent, "claude-code", StringComparison.Ordinal))
        {
            Assert.Contains(opening, argv, StringComparer.Ordinal);
            var prompt = argv.SkipWhile(static a => !string.Equals(a, "--append-system-prompt", StringComparison.Ordinal)).Skip(1).FirstOrDefault();
            Assert.NotNull(prompt);
            Assert.Contains("Follow the repo rules.", prompt, StringComparison.Ordinal);
            Assert.Contains(file, prompt, StringComparison.Ordinal);
            return;
        }

        var inline = Assert.Single(argv, a => a.StartsWith(opening + " ", StringComparison.Ordinal));
        Assert.Contains("Follow the repo rules.", inline, StringComparison.Ordinal);
        Assert.Contains(file, inline, StringComparison.Ordinal);
        Assert.DoesNotContain("--append-system-prompt", argv, StringComparer.Ordinal);
    }
}

using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

// An agent without a title is told apart by where it works, said first: a pill cuts a name at its end.
public sealed partial class PhoneWallTests
{
    private static SessionRowView Untitled(string id, string? repo, string? worktree) =>
        Session(id) with { Title = null, ProviderLabel = "Claude Code", Repo = repo, Worktree = worktree };

    [Fact]
    public async Task Agents_without_a_title_are_named_by_their_folder_and_repo_before_their_provider()
    {
        _sessions.AddRange([Untitled("a", "shop", ".claude/worktrees/export"), Untitled("b", "blog", worktree: null), Untitled("c", repo: null, "/code/notes/"), Session("d")]);
        using var wall = Wall();

        await wall.Refresh(Cancel);

        Assert.Equal(["export, shop, Claude Code", "blog, Claude Code", "notes, Claude Code", "t-d"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_folder_named_as_its_repo_is_said_once_and_an_agent_with_neither_keeps_its_providers_name()
    {
        _sessions.AddRange([Untitled("a", "shop", "/code/shop"), Untitled("b", repo: null, worktree: null)]);
        using var wall = Wall();

        await wall.Refresh(Cancel);

        Assert.Equal(["shop, Claude Code", "Claude Code"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }
}

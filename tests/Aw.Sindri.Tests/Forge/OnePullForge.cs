using Aw.Forge.Core.Ports;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Forge;

namespace Aw.Sindri.Tests.Forge;

/// <summary>The real port adapter over the file-backed forge in a temporary directory, holding one open pull request (acme/api#1) with green checks, and counting the thread list reads.</summary>
internal sealed class OnePullForge : IDisposable
{
    internal const string Link = "https://github.com/acme/api/pull/1";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("aw-sindri-one-pull-");
    private readonly IForgeSeed _seed;
    private readonly ForgeRef _pull;

    private OnePullForge()
    {
        var forge = ForgeAdapters.Create(new ForgeSettings("file", ["github.com"]), name => name == "AW_STATE_DIR" ? _directory.FullName : null, TimeProvider.System).Value;
        _seed = (IForgeSeed)forge;
        _pull = forge.Parse(Link).Value;
        Forge = new CountedForge(forge);
        Pulls = new ForgePullRequests(Forge);
    }

    /// <summary>The head the pull request was opened with.</summary>
    internal static string Head { get; } = new('a', 40);

    /// <summary>The head <see cref="MoveHead"/> moves it to.</summary>
    internal static string NextHead { get; } = new('b', 40);

    internal CountedForge Forge { get; }

    internal IPullRequests Pulls { get; }

    internal static async Task<OnePullForge> Open(CancellationToken cancellationToken)
    {
        var world = new OnePullForge();
        var opened = await world.Pulls.Open(new OpenPull(new PullRepo("github.com", "acme", "api"), "feat/x", "main", Head, "Add retry budget", "Body", Draft: false, Marker: null), cancellationToken);
        Assert.Equal(Link, opened.Value.Link);
        _ = world._seed.SeedChecks(new SeedChecksRequest(world._pull, ChecksState.Passing, [], new Dictionary<string, string>(StringComparer.Ordinal), Passed: 1, Runs: [new CheckRun("ui", "actions", "success", Head)])).Value;
        return world;
    }

    /// <summary>Adds an open review thread and a top-level comment, which is no thread.</summary>
    internal void Comment()
    {
        foreach (var kind in new[] { CommentKind.Thread, CommentKind.Comment })
        {
            _ = _seed.SeedThread(new SeedThreadRequest(_pull, kind, "reviewer", "MEMBER", IsBot: false, kind == CommentKind.Thread ? "src/a.cs" : null, "Please fix this")).Value;
        }
    }

    /// <summary>Moves the head as someone else's push would; the checks are gone with it.</summary>
    internal void MoveHead() => _ = _seed.AdvanceHead(_pull, NextHead).Value;

    public void Dispose() => _directory.Delete(recursive: true);
}

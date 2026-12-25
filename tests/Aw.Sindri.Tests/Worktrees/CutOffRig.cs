using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A real git repo whose checkout can be held: in a smudge filter (files still being written, the tree locked) or in the post-checkout hook (files written, the tree unlocked).</summary>
internal sealed class CutOffRig : IDisposable
{
    internal static readonly string[] Identity = ["-c", "user.email=test@example.invalid", "-c", "user.name=test"];

    private CutOffRig(TempGitRepo repo)
    {
        Repo = repo;
    }

    internal TempHome Home { get; } = new();

    internal TempGitRepo Repo { get; }

    /// <summary>The file a held shell writes its process id to.</summary>
    internal string HeldPid => Path.Combine(Home.Path, "held.pid");

    /// <summary>Shell text that writes the process id and then runs <paramref name="hold"/>.</summary>
    internal string Held(string hold) => $"echo $$ > '{HeldPid}.new'; mv '{HeldPid}.new' '{HeldPid}'; {hold}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Repo.Dispose();
        Home.Dispose();
    }

    internal string TreeOf(string name) => FakeToolkit.TreeOf(Home, name);

    /// <summary>A repo with 'a.txt' and <paramref name="files"/> files '*.slow', each held by <paramref name="hold"/> while git checks it out.</summary>
    internal static async Task<CutOffRig> WithSlowFiles(string hold, int files = 1)
    {
        var rig = new CutOffRig(await TempGitRepo.Create());
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, ".gitattributes"), "*.slow filter=slow\n", Token);
        for (var i = 0; i < files; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, string.Create(CultureInfo.InvariantCulture, $"b{i}.slow")), "b\n", Token);
        }

        await rig.CommitFiles();
        _ = await rig.Repo.Git("config", "filter.slow.smudge", rig.Held(hold) + "; cat");
        return rig;
    }

    /// <summary>A repo with 'a.txt' whose post-checkout hook is held by <paramref name="hold"/>.</summary>
    internal static async Task<CutOffRig> WithSlowHook(string hold)
    {
        var rig = new CutOffRig(await TempGitRepo.Create());
        await rig.CommitFiles();
        await rig.Hook("post-checkout", rig.Held(hold));
        return rig;
    }

    /// <summary>A repo with 'a.txt' where the first branch that git writes is held by <paramref name="hold"/>: 'worktree add -b' writes it before it makes the folder.</summary>
    internal static async Task<CutOffRig> WithSlowBranch(string hold)
    {
        var rig = new CutOffRig(await TempGitRepo.Create());
        await rig.CommitFiles();
        await rig.Hook("reference-transaction", $"[ \"$1\" = committed ] && [ ! -f '{rig.HeldPid}' ] || exit 0\n{rig.Held(hold)}");
        return rig;
    }

    private async Task Hook(string name, string body)
    {
        var hooks = Directory.CreateDirectory(Path.Combine(Repo.Path, ".git", "slow-hooks")).FullName;
        var hook = Path.Combine(hooks, name);
        await File.WriteAllTextAsync(hook, "#!/bin/sh\n" + body + "\n", Token);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _ = await Repo.Git("config", "core.hooksPath", hooks);
    }

    private async Task CommitFiles()
    {
        await File.WriteAllTextAsync(Path.Combine(Repo.Path, "a.txt"), "a\n", Token);
        _ = await Repo.Git("add", "-A");
        _ = await Repo.Git([.. IsolatedGit.NoHooks, .. Identity, "commit", "-q", "-m", "files"]);
    }

    /// <summary>Starts a make, waits until its shell is held, runs <paramref name="meanwhile"/> and cancels the make.</summary>
    /// <returns>What the make answers; its cancellation is thrown.</returns>
    internal async Task<T> CutOff<T>(Func<CancellationToken, ValueTask<T>> make, Func<Task>? meanwhile = null)
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var making = make(caller.Token).AsTask();
        while (!making.IsCompleted && !File.Exists(HeldPid))
        {
            await Task.Delay(20, Token);
        }

        Assert.False(making.IsCompleted, "the make ended before it was cut off");
        await (meanwhile?.Invoke() ?? Task.CompletedTask);
        await caller.CancelAsync();
        return await making;
    }

    /// <summary>Passes when the held shell ends: it does so within 10 s only when the whole tree of processes was ended.</summary>
    internal async Task AssertHeldShellEnds()
    {
        var pid = int.Parse(await File.ReadAllTextAsync(HeldPid, Token), CultureInfo.InvariantCulture);
        try
        {
            using var held = Process.GetProcessById(pid);
            await held.WaitForExitAsync(Token).WaitAsync(TimeSpan.FromSeconds(10), Token);
        }
        catch (ArgumentException)
        {
            // it is gone already
        }
    }
}

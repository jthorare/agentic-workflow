using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Workshop.Core;
using Aw.Workshop.Infrastructure;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: a person approves exactly the steps of a repo's workshop file; a session reads them and can't approve.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopApprovalTests
{
    [Fact]
    public async Task A_new_file_is_not_approved_and_shows_the_names_of_its_settings_and_no_value()
    {
        using var rig = await WorkshopRig.Create();
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, ".env"), "TOKEN=hunter2-hunter2", TestContext.Current.CancellationToken);

        var workshop = (await rig.Get()).Value;

        Assert.False(workshop.Approved);
        Assert.Null(workshop.Approval);
        Assert.Equal(["api", "web"], workshop.Steps.Select(static s => s.Name), StringComparer.Ordinal);
        Assert.Equal(".env", workshop.Steps[0].Settings);
        var settings = Assert.Single(workshop.SettingsFiles);
        Assert.Equal((".env", true, "TOKEN"), (settings.Path, settings.Found, Assert.Single(settings.Names)));
        Assert.DoesNotContain("hunter2", System.Text.Json.JsonSerializer.Serialize(workshop, SliceHarness.Json), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_approval_holds_after_a_restart_and_in_another_worktree_of_the_repo()
    {
        using var rig = await WorkshopRig.Create();
        var tree = await rig.Worktree("feature");
        var hash = (await rig.Get()).Value.Hash;

        var kept = (await rig.Approve(hash)).Value;

        Assert.Equal(("demo", hash, KnownInstants.Epoch), (kept.Repo, kept.Hash, kept.At));
        Assert.True((await rig.Get()).Value.Approved);
        var there = (await rig.Get(worktree: tree)).Value;
        Assert.Equal((tree, true), (there.Worktree, there.Approved));
    }

    [Fact]
    public async Task A_changed_settings_file_asks_again_and_the_old_one_stays_approved()
    {
        using var rig = await WorkshopRig.Create();
        var file = Path.Combine(rig.Repo.Path, ".env");
        var ct = TestContext.Current.CancellationToken;
        var missing = (await rig.Get()).Value;
        Assert.False(Assert.Single(missing.SettingsFiles).Found);
        _ = (await rig.Approve(missing.Hash)).Value;

        await File.WriteAllTextAsync(file, "MODE=one", ct);
        var first = (await rig.Get()).Value;
        Assert.False(first.Approved);
        _ = (await rig.Approve(first.Hash)).Value;

        await File.WriteAllTextAsync(file, "MODE=two", ct);
        Assert.False((await rig.Get()).Value.Approved);
        Assert.Equal(WorkshopErrors.WorkshopChanged.Code, (await rig.Approve(first.Hash)).Error.Code);

        await File.WriteAllTextAsync(file, "MODE=one", ct);
        Assert.True((await rig.Get()).Value.Approved);
    }

    [Fact]
    public async Task Changed_steps_come_with_the_ones_a_person_approved_before()
    {
        using var rig = await WorkshopRig.Create();
        var first = (await rig.Get()).Value;
        Assert.Null(first.Previous);
        _ = (await rig.Approve(first.Hash)).Value;
        Assert.Null((await rig.Get()).Value.Previous);

        WorkshopRig.Write(rig.Repo.Path, WorkshopRig.File.Replace("api.py", "api2.py", StringComparison.Ordinal));
        var changed = (await rig.Get()).Value;

        Assert.False(changed.Approved);
        Assert.Equal(["python3", "api.py", "{port}"], changed.Previous?[0].Run);
    }

    [Fact]
    public async Task A_changed_step_asks_again_and_the_old_steps_stay_approved()
    {
        using var rig = await WorkshopRig.Create();
        _ = (await rig.Approve((await rig.Get()).Value.Hash)).Value;

        WorkshopRig.Write(rig.Repo.Path, WorkshopRig.File.Replace("web.py", "other.py", StringComparison.Ordinal));
        Assert.False((await rig.Get()).Value.Approved);

        WorkshopRig.Write(rig.Repo.Path, WorkshopRig.File);
        Assert.True((await rig.Get()).Value.Approved);
    }

    [Fact]
    public async Task An_approval_of_steps_that_changed_since_is_refused_and_nothing_is_kept()
    {
        using var rig = await WorkshopRig.Create();
        var seen = (await rig.Get()).Value.Hash;
        WorkshopRig.Write(rig.Repo.Path, WorkshopRig.File.Replace("web.py", "other.py", StringComparison.Ordinal));

        Assert.Equal(WorkshopErrors.WorkshopChanged.Code, (await rig.Approve(seen)).Error.Code);
        Assert.False(File.Exists(rig.ApprovalsFile));
    }

    [Theory]
    [InlineData("session")]
    [InlineData("launched")]
    [InlineData("mate")]
    [InlineData("service")]
    public async Task Only_the_owner_in_person_approves(string who)
    {
        using var rig = await WorkshopRig.Create();
        var hash = (await rig.Get()).Value.Hash;
        var builder = new CallerContextBuilder();
        var caller = (who switch
        {
            "session" => builder.Session(),
            "launched" => builder.Launched(),
            "mate" => builder.Mate(),
            _ => builder.Service("setup"),
        }).InRepo("demo").Build();

        Assert.Equal(SindriErrors.AuthRefused.Code, (await rig.Approve(hash, caller)).Error.Code);
        Assert.False(File.Exists(rig.ApprovalsFile));
    }

    [Fact]
    public async Task A_session_reads_the_steps_and_the_approval()
    {
        using var rig = await WorkshopRig.Create();
        _ = (await rig.Approve((await rig.Get()).Value.Hash)).Value;

        Assert.True((await rig.Get(new CallerContextBuilder().Session().InRepo("demo").Build())).Value.Approved);
    }

    [Fact]
    public async Task Another_repo_with_the_same_steps_needs_its_own_approval()
    {
        using var rig = await WorkshopRig.Create();
        WorkshopRig.Write(rig.Other.Path, WorkshopRig.File);
        var hash = (await rig.Get()).Value.Hash;
        _ = (await rig.Approve(hash)).Value;

        var other = (await rig.Get(repo: "other")).Value;

        Assert.Equal((hash, false), (other.Hash, other.Approved));
    }

    [Fact]
    public async Task The_same_name_for_another_folder_asks_again()
    {
        using var rig = await WorkshopRig.Create();
        WorkshopRig.Write(rig.Other.Path, WorkshopRig.File);
        var hash = (await rig.Get()).Value.Hash;
        _ = (await rig.Approve(hash)).Value;

        rig.Move(rig.Other.Path);
        var moved = (await rig.Get()).Value;

        Assert.Equal(("demo", hash, false), (moved.Repo, moved.Hash, moved.Approved));
    }

    [Fact]
    public async Task A_folder_that_is_no_worktree_of_the_repo_is_refused()
    {
        using var rig = await WorkshopRig.Create();
        using var stray = await TempGitRepo.Create();

        Assert.Equal(SindriErrors.InvalidInput.Code, (await rig.Get(worktree: stray.Path)).Error.Code);
        Assert.Equal(SindriErrors.InvalidInput.Code, (await rig.Get(repo: "demo", worktree: rig.Other.Path)).Error.Code);
    }

    [Fact]
    public async Task A_folder_inside_a_worktree_stands_for_that_worktree()
    {
        using var rig = await WorkshopRig.Create();
        var tree = await rig.Worktree("feature");
        var inside = Directory.CreateDirectory(Path.Combine(tree, "src", "deep")).FullName;

        Assert.Equal(tree, (await rig.Get(worktree: inside)).Value.Worktree);
    }

    [Fact]
    public async Task The_approvals_are_the_owners_alone_and_a_damaged_file_approves_nothing()
    {
        using var rig = await WorkshopRig.Create();
        var hash = (await rig.Get()).Value.Hash;
        _ = (await rig.Approve(hash)).Value;
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(rig.ApprovalsFile));
        }

        await File.WriteAllTextAsync(rig.ApprovalsFile, "{", TestContext.Current.CancellationToken);

        Assert.Equal(WorkshopErrors.WorkshopApprovalsUnusable.Code, (await rig.Get()).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopApprovalsUnusable.Code, (await rig.Approve(hash)).Error.Code);
        Assert.Equal("{", await File.ReadAllTextAsync(rig.ApprovalsFile, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_worktree_without_the_file_says_so()
    {
        using var rig = await WorkshopRig.Create();

        Assert.Equal(WorkshopErrors.WorkshopFileMissing.Code, (await rig.Get(repo: "other")).Error.Code);
    }

    [Fact]
    public async Task A_legacy_five_field_approval_file_still_reads_and_covers_own_commits()
    {
        using var rig = await WorkshopRig.Create();
        var hash = (await rig.Get()).Value.Hash;
        var root = new FileWorkshopFiles().Normal(rig.Repo.Path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(rig.ApprovalsFile) ?? rig.Repo.Path);
        var legacy = $$"""{"approvals":[{"repo":"demo","root":"{{root.Replace("\\", "\\\\", StringComparison.Ordinal)}}","hash":"{{hash}}","at":"2026-01-01T00:00:00.0000000Z","by":"human:cli"}]}""";
        await File.WriteAllTextAsync(rig.ApprovalsFile, legacy, TestContext.Current.CancellationToken);

        var workshop = (await rig.Get()).Value;

        Assert.True(workshop.Approved);
        Assert.Equal((null, null), (workshop.Approval?.Worktree, workshop.Approval?.Commit));
    }
}

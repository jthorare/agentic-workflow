using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.Skills;

/// <summary>Where a result's path outputs may lie (issue 4967): the real path of each, under the real path of an allowed folder. Real folders and links, so the integration lane.</summary>
[Lane(TestLane.Integration)]
public sealed class SkillResultContainmentTests : IDisposable
{
    private static readonly DateTimeOffset _started = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);

    private readonly string _root = Directory.CreateTempSubdirectory("aw-skill-containment-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private string Made(string name)
    {
        var path = Path.Combine(_root, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "findings");
        return path;
    }

    private string Link(string name, string target) => Directory.CreateSymbolicLink(Path.Combine(_root, name), target).FullName;

    private IReadOnlyList<string> Allowed() => [Folder("worktree"), Folder("run"), Folder("state/acme-api"), Folder("state/bugfix/acme-api")];

    private static SkillResultDecision Decide(string path, IReadOnlyList<string>? folders)
    {
        var file = new SkillResultFile(Encoding.UTF8.GetBytes($$"""{"skill":"review","verdict":"PASS","review_file":"{{path}}"}"""), _started.AddMinutes(30));
        return SkillResultReader.Decide(new SkillResultInput(file, "review", SkillFixtures.Review, _started, LastHandledTurnEnd: null, static p => File.Exists(p) || Directory.Exists(p))
        {
            Bounds = folders is null ? null : new SkillPathBounds(folders, SkillResultFiles.RealPath),
        });
    }

    private static void Refused(SkillResultDecision decision, string path)
    {
        Assert.Equal((SkillResultKind.StepFailed, SindriErrors.SkillOutputInvalid.Code), (decision.Kind, decision.Error?.Code));
        Assert.Contains($"'{path}', which is outside", decision.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("worktree/review.json")]
    [InlineData("run/.sindri-out/review.json")]
    [InlineData("state/acme-api/reviews/42.json")]
    [InlineData("state/bugfix/acme-api/eng-1/resolution.md")]
    public void A_file_under_an_allowed_folder_completes(string name)
    {
        var folders = Allowed();

        Assert.Equal(SkillResultKind.Complete, Decide(Made(name), folders).Kind);
    }

    [Theory]
    [InlineData("elsewhere/review.json")]
    [InlineData("run-2/review.json")]
    [InlineData("state/acme-web/reviews/42.json")]
    public void A_file_outside_every_folder_fails_the_step_and_names_the_path_and_the_folders(string name)
    {
        var folders = Allowed();
        var path = Made(name);

        var decision = Decide(path, folders);

        Refused(decision, path);
        Assert.All(folders, folder => Assert.Contains(folder, decision.Detail, StringComparison.Ordinal));
    }

    [Fact]
    public void Dots_that_lead_out_are_refused()
    {
        var folders = Allowed();
        _ = Made("elsewhere/review.json");
        var path = $"{_root}/worktree/../elsewhere/review.json";

        Refused(Decide(path, folders), path);
    }

    [Fact]
    public void Dots_that_stay_inside_complete()
    {
        var folders = Allowed();
        _ = Folder("worktree/src");
        _ = Made("worktree/review.json");

        Assert.Equal(SkillResultKind.Complete, Decide($"{_root}/worktree/src/../review.json", folders).Kind);
    }

    [Fact]
    public void A_link_inside_the_worktree_that_points_outside_is_refused()
    {
        var folders = Allowed();
        _ = Made("elsewhere/deep/review.json");
        _ = Link("worktree/out", Path.Combine(_root, "elsewhere"));
        var path = $"{_root}/worktree/out/deep/review.json";

        var decision = Decide(path, folders);

        Refused(decision, path);
        Assert.DoesNotContain($"{_root}/elsewhere", decision.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Dots_after_a_link_are_read_from_where_the_link_leads()
    {
        var folders = Allowed();
        _ = Folder("elsewhere/deep");
        _ = Made("elsewhere/review.json");
        _ = Link("worktree/out", Path.Combine(_root, "elsewhere", "deep"));
        var path = $"{_root}/worktree/out/../review.json";

        Refused(Decide(path, folders), path);
    }

    [Fact]
    public void A_folder_and_a_file_reached_through_different_links_are_compared_by_their_real_paths()
    {
        _ = Made("real/review.json");
        var alias = Link("alias", Path.Combine(_root, "real"));

        Assert.Equal(SkillResultKind.Complete, Decide($"{_root}/real/review.json", [alias]).Kind);
        Assert.Equal(SkillResultKind.Complete, Decide($"{alias}/review.json", [Path.Combine(_root, "real")]).Kind);
    }

    [Fact]
    public void Without_folders_any_file_that_exists_completes()
    {
        Assert.Equal(SkillResultKind.Complete, Decide(Made("elsewhere/review.json"), folders: null).Kind);
    }

    [Fact]
    public void The_watch_bounds_its_result_only_when_it_holds_folders()
    {
        var watch = new SkillWatch(A.FirstLaunchId.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, "/run", _started);

        Assert.Null(SkillResultFiles.BoundsOf(watch));
        Assert.Equal(["/run"], SkillResultFiles.BoundsOf(watch with { ResultFolders = ["/run"] })?.Folders);
    }
}

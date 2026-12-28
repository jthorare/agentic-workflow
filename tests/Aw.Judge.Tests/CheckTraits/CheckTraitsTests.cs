using Aw.Judge.Core.Providers;
using Aw.Judge.Features.CheckTraits;
using Aw.Judge.Infrastructure.Processes;
using Aw.Judge.Infrastructure.Traits;
using Aw.Judge.Testing;

namespace Aw.Judge.Tests.CheckTraits;

// trait-check (cutover spec §5.2, unit 6.2): the repo's traits (<repo>/.agents/traits/*.yaml, overlaid by
// <state>/traits/<repo-name>/*.yaml) judged against a diff or whole files in batched Jev requests. The tests run the
// service over a temp git repo and a stub Jev.
public sealed class CheckTraitsTests
{
    private static readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_edit_reports_a_block_trait_the_diff_breaks()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.True(result.IsSuccess);
        var finding = Assert.Single(result.Value.Findings);
        Assert.Equal(("no-todo", "block", "src/app.ts"), (finding.Trait, finding.Severity, finding.File));
        Assert.Equal(("Open an issue and link it.", ".agents/traits/no-todo.yaml"), (finding.Guidance, finding.Details));
        _ = Assert.Single(harness.Jev.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_skips_a_file_no_trait_path_matches_without_asking_jev()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("docs/readme.md").Build(), _ct);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Findings);
        Assert.False(result.Value.JevUnavailable);
        Assert.Empty(harness.Jev.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_with_jev_excluded_by_the_allowlist_is_jev_unavailable_and_reports_nothing()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Stop().Allowing(ProviderName.Rules).Build(), _ct);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.JevUnavailable);
        Assert.Equal("excluded", result.Value.Reason);
        Assert.Empty(result.Value.Findings);
        Assert.Empty(harness.Jev.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_with_jev_unreachable_is_jev_unavailable_and_logs_why()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, FakeBatchClassifier.Unavailable());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.True(result.Value.JevUnavailable);
        Assert.Equal("no-api-key", result.Value.Reason);
        Assert.Contains(harness.Log.Entries, entry => entry["event"]?.GetValue<string>() == "jev-unavailable" && entry["reason"]?.GetValue<string>() == "no-api-key");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_in_a_repo_without_traits_skips_without_asking_jev()
    {
        using var repo = new TraitRepo();
        File.Delete(Path.Combine(repo.Root, ".agents", "traits", "no-todo.yaml"));
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Stop().Build(), _ct);

        Assert.Equal(new CheckTraitsResponse([]), result.Value);
        Assert.Empty(harness.Jev.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_stop_judges_the_branch_diff_against_origin_main()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Stop().Build(), _ct);

        Assert.True(result.IsSuccess);
        _ = Assert.Single(result.Value.Findings);
        Assert.Contains(harness.Jev.Asked, batch => batch.State?.ToJsonString().Contains("origin/main", StringComparison.Ordinal) == true);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_stop_reports_only_block_traits()
    {
        using var repo = new TraitRepo();
        repo.Write(".agents/traits/no-todo.yaml", TraitRepo.TraitText.Replace("severity: block", "severity: warn", StringComparison.Ordinal));
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var stop = await harness.Service.Handle(A.CheckTraitsRequest().Stop().Build(), _ct);
        var edit = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.Empty(stop.Value.Findings);
        Assert.Equal("warn", Assert.Single(edit.Value.Findings).Severity);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_reports_from_a_probability_of_0_8_in_edit_and_stop_mode()
    {
        using var repo = new TraitRepo();
        using var below = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating(p: 0.75));
        using var above = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating(p: 0.82));

        var editBelow = await below.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);
        var stopBelow = await below.Service.Handle(A.CheckTraitsRequest().Stop().Build(), _ct);
        var editAbove = await above.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);
        var stopAbove = await above.Service.Handle(A.CheckTraitsRequest().Stop().Build(), _ct);

        Assert.Empty(editBelow.Value.Findings);
        Assert.Empty(stopBelow.Value.Findings);
        _ = Assert.Single(editAbove.Value.Findings);
        _ = Assert.Single(stopAbove.Value.Findings);
        Assert.Contains(below.Log.Entries, entry => entry["event"]?.GetValue<string>() == "assessment" && entry["reported"]?.GetValue<bool>() == false);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_min_p_still_lowers_the_edit_threshold()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating(p: 0.7));

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build() with { MinProbability = 0.6 }, _ct);

        _ = Assert.Single(result.Value.Findings);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_skips_a_trait_the_repos_oxlint_already_enforces()
    {
        using var repo = new TraitRepo();
        repo.Write(".agents/traits/no-todo.yaml", TraitRepo.TraitText + "\ncovered_by_linter: oxlint");
        repo.Write(".oxlintrc.json", "{}");
        repo.Write("package.json", "{\"devDependencies\":{\"oxlint\":\"1.0.0\"}}");
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.Empty(result.Value.Findings);
        Assert.Empty(harness.Jev.Asked);
        Assert.Contains(harness.Log.Entries, entry => entry["event"]?.GetValue<string>() == "skipped" && entry["reason"]?.GetValue<string>() == "covered-by-linter" && entry["trait"]?.GetValue<string>() == "no-todo");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("eslint", "eslint.config.js", "{}", "package.json", "{\"devDependencies\":{\"eslint\":\"9.0.0\"}}")]
    [InlineData("eslint", ".eslintrc.json", "{}", "package.json", "{\"devDependencies\":{\"eslint\":\"8.0.0\"}}")]
    [InlineData("ruff", "ruff.toml", "", "pyproject.toml", "")]
    [InlineData("ruff", "pyproject.toml", "[tool.ruff]\nline-length = 100", "README.md", "")]
    [InlineData("dotnet-format", ".editorconfig", "root = true", "global.json", "{}")]
    [InlineData("dotnet-format", ".editorconfig", "root = true", "Directory.Build.props", "<Project />")]
    public async Task CheckTraits_skips_a_trait_when_the_named_linter_is_set_up(string linter, string fileA, string textA, string fileB, string textB)
    {
        using var repo = new TraitRepo();
        repo.Write(".agents/traits/no-todo.yaml", TraitRepo.TraitText + "\ncovered_by_linter: " + linter);
        repo.Write(fileA, textA);
        if (!string.Equals(fileA, fileB, StringComparison.Ordinal))
        {
            repo.Write(fileB, textB);
        }

        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.Empty(result.Value.Findings);
        Assert.Empty(harness.Jev.Asked);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task CheckTraits_still_runs_a_linter_covered_trait_when_the_linter_is_not_set_up(bool config, bool dependency)
    {
        using var repo = new TraitRepo();
        repo.Write(".agents/traits/no-todo.yaml", TraitRepo.TraitText + "\ncovered_by_linter: oxlint");
        if (config)
        {
            repo.Write(".oxlintrc.json", "{}");
        }

        if (dependency)
        {
            repo.Write("package.json", "{\"devDependencies\":{\"oxlint\":\"1.0.0\"}}");
        }

        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        _ = Assert.Single(result.Value.Findings);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_runs_a_trait_that_names_a_linter_nobody_knows()
    {
        using var repo = new TraitRepo();
        repo.Write(".agents/traits/no-todo.yaml", TraitRepo.TraitText + "\ncovered_by_linter: mystery-lint");
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        _ = Assert.Single(result.Value.Findings);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_scan_reads_whole_files_and_reports_each_finding_with_its_file()
    {
        using var repo = new TraitRepo();
        repo.Write("src/other.ts", "export const b = 2;\n");
        _ = repo.Git("add", "-A");
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Scan("src").Build(), _ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(["src/app.ts", "src/other.ts"], result.Value.Findings.Select(finding => finding.File).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Contains(harness.Jev.Asked, batch => batch.State?.ToJsonString().Contains("export const b = 2;", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(harness.Log.Entries, entry => entry["event"]?.GetValue<string>() == "assessment");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_redacts_a_secret_in_the_diff_before_it_reaches_jev_and_the_log()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        _ = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        var state = Assert.Single(harness.Jev.Asked).State?.ToJsonString();
        Assert.Contains("TODO: remove", state, StringComparison.Ordinal);
        Assert.DoesNotContain(SampleSecrets.GitHubToken, state, StringComparison.Ordinal);
        Assert.All(harness.Log.Entries, entry => Assert.DoesNotContain(SampleSecrets.GitHubToken, entry.ToJsonString(), StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_honours_a_trait_ignore_file_comment_and_asks_nothing_when_all_are_ignored()
    {
        using var repo = new TraitRepo();
        repo.Write("src/app.ts", "// trait-ignore-file no-todo: generated\nexport const a = 1;\n// TODO: remove\n");
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.Equal(new CheckTraitsResponse([]), result.Value);
        Assert.Empty(harness.Jev.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_judges_a_file_git_does_not_track_yet_as_a_new_file()
    {
        using var repo = new TraitRepo();
        repo.Write("src/new.ts", "// TODO: later\n");
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/new.ts").Build(), _ct);

        Assert.Equal("src/new.ts", Assert.Single(result.Value.Findings).File);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_lets_an_overlay_trait_replace_the_repo_trait_of_the_same_name()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());
        _ = Directory.CreateDirectory(harness.Overlay);
        await File.WriteAllTextAsync(Path.Combine(harness.Overlay, "no-todo.yaml"), TraitRepo.TraitText.Replace("src/**", "lib/**", StringComparison.Ordinal), _ct);

        var result = await harness.Service.Handle(A.CheckTraitsRequest().Edit("src/app.ts").Build(), _ct);

        Assert.Equal(new CheckTraitsResponse([]), result.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task CheckTraits_outside_a_repo_skips()
    {
        using var repo = new TraitRepo();
        using var harness = new CheckTraitsHarness(repo, CheckTraitsHarness.Violating());
        using var elsewhere = new TempStateDirectory();
        var service = new CheckTraitsService(
            new SystemProcessRunner(Environment.GetEnvironmentVariable),
            new FileTraitStore(elsewhere.Path),
            new FileTraitFiles(elsewhere.Path),
            harness.Log,
            new FileTraitCheckSessions(Path.Combine(elsewhere.Path, "sessions"), TimeProvider.System),
            new TraitAnswers(new JevTraitJudge(harness.Jev, new FakeInputRedactor(), new InMemoryJudgeConfigStore()), harness.Cache, harness.Log, TimeProvider.System));

        var result = await service.Handle(A.CheckTraitsRequest().Stop().Build(), _ct);

        Assert.Equal(new CheckTraitsResponse([]), result.Value);
    }
}

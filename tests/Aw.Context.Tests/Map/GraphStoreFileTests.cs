using Aw.Context.Infrastructure.Graph;
using Aw.Context.Infrastructure.Map;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Testing.Map;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Map;

public sealed class GraphStoreFileTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task The_store_and_its_wal_and_shm_are_0600_in_a_0700_folder()
    {
        var settings = SettingsFromEnvironment.Read(_home.Environment);
        using var database = new ContextDatabase(settings, new FakeTimeProvider());

        _ = await new SqliteGraphStore(database, settings).SaveCurrent(SampleMap.Build(), SampleMap.At, TestContext.Current.CancellationToken);

        Assert.Equal(settings.DatabasePath, Path.Combine(_home.Root, "context", "context.db"));
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(settings.Home));
        foreach (var file in new[] { settings.DatabasePath, settings.DatabasePath + "-wal", settings.DatabasePath + "-shm" }.Where(File.Exists))
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_read_never_creates_the_store()
    {
        var settings = SettingsFromEnvironment.Read(_home.Environment);
        using var database = new ContextDatabase(settings, new FakeTimeProvider());

        var current = await new SqliteGraphStore(database, settings).Current(TestContext.Current.CancellationToken);

        Assert.Null(current.Value);
        Assert.False(File.Exists(settings.DatabasePath));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_map_review_columns_are_migration_0004_after_the_scrub_ruleset_one_and_the_proposal_runs_table_0005_and_the_intent_links_0006_and_their_creation_time_0007_and_the_map_publish_tables_0010_and_the_name_link_rule_0011_and_the_map_ruleset_0012_and_the_dropped_role_counts_0013_and_the_concept_hints_0014_and_the_scope_runs_0015_and_the_roll_up_count_0016_and_the_map_structure_reason_0017() =>
        Assert.Equal("1 s1a_repo_docs, 2 s3a_graph, 3 s2w_scrub_ruleset, 4 s4_map_review, 5 s4_proposal_runs, 6 s5b_intent_links, 7 s5b_intent_created, 8 s5c_change_stamp, 9 s5c_intent_stamp, 10 s4p_map_publish, 11 s5e_intent_link_name, 12 s5f_map_ruleset, 13 s6_map_dropped_roles, 14 s5g_concept_hint, 15 s6_scope_runs, 16 s4_rollup_count, 17 s5_map_checks, 18 s4_record_store, 19 s4_backfill_before, 20 s4_project_fields, 21 s5h_concept_synthesis, 22 s4_source_backoff, 23 s4_project_description, 24 s5i_label_cache, 25 s4_map_head_index_commit, 26 s5j_surface_pick, 27 s9_intent_link_alias, 28 s9_map_pin_hashes, 29 s4_pr_link_reread, 30 s2b_pull_facts, 31 s1_review_library, 32 s1l_linear_hub, 33 s1_library_links, 34 s1_library_ref_line, 35 s1l_linear_lookups_more, 36 s1l_linear_state_names, 37 s5k_concept_answers, 38 s1l_linear_comments_and_project_updates, 39 s5c_intent_record_stamp_columns, 40 s1l_linear_issue_parent, 41 s1l_linear_initiatives", string.Join(", ", ContextDatabase.Migrations.Select(m => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{m.Version} {m.Name}"))));

    [Fact, Trait("Lane", "integration")]
    public async Task The_fixture_map_round_trips_through_yaml_the_store_and_back()
    {
        var path = FixtureMap.WriteTo(_home.Root);
        var file = await new MapFileReader(FixtureMap.Json).Read(path, TestContext.Current.CancellationToken);
        var map = Maps.Checked(file.Value.Document);
        var settings = SettingsFromEnvironment.Read(_home.Environment);
        using var database = new ContextDatabase(settings, new FakeTimeProvider());
        var store = new SqliteGraphStore(database, settings);

        var saved = await store.SaveCurrent(map, SampleMap.At, TestContext.Current.CancellationToken);
        var read = await store.Read(saved.Value.Number, TestContext.Current.CancellationToken);

        Assert.Equal(Canonical.Of(map.Graph), Canonical.Of(read.Value));
    }
}

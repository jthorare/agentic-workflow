using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Results;

namespace Aw.Context.Tests.SynthesizeConcepts;

/// <summary>A run groups again only when something it reads changed since the last run that finished; otherwise it loads no vector and scans nothing.</summary>
[Trait("Lane", "unit")]
public sealed class ConceptSynthesisNoChangeTests
{
    // Three records about one thing, run once: the state every test here starts from.
    private static async Task<SynthesisRig> Finished()
    {
        var rig = await Checkout();
        _ = await rig.Run();
        return rig;
    }

    private static async Task<SynthesisRig> Checkout()
    {
        var rig = new SynthesisRig();
        await rig.Add("linear", "linear:issue/ENG-1", 0);
        await rig.Add("github", "github:pr/acme/shop/2", 5);
        await rig.Add("slack", "slack:msg/C1/3", 10);
        return rig;
    }

    private static async Task<ConceptSynthesisReport> RunsInFull(SynthesisRig rig, int maxTokens = 50_000, ConceptSynthesisSettings? settings = null, IReadOnlyList<string>? libraryRoots = null)
    {
        var before = rig.Records.VectorRowsRead;
        var report = await rig.Run(maxTokens, settings, libraryRoots);
        Assert.True(rig.Records.VectorRowsRead > before + 1, "the run loaded no vectors");
        Assert.NotEmpty(report.Cosines);   // only a run that groups has them
        return report;
    }

    private static async Task<ConceptSynthesisReport> Skips(SynthesisRig rig, ConceptSynthesisSettings? settings = null, IReadOnlyList<string>? libraryRoots = null)
    {
        var before = (rig.Scan.Calls, rig.Records.VectorRowsRead, rig.Asked);
        var report = await rig.Run(settings: settings, libraryRoots: libraryRoots);
        Assert.Equal(before, (rig.Scan.Calls, rig.Records.VectorRowsRead, rig.Asked));
        return report;
    }

    [Fact]
    public async Task A_second_run_with_no_change_scans_nothing_loads_no_vector_and_asks_no_model()
    {
        var rig = await Checkout();
        await rig.AddUnembedded("docs", "docs:doc/new.md");
        var first = await rig.Run();

        var second = await Skips(rig);

        // the counts are still those of the whole store; only the cosines, which nothing measured, are left out
        Assert.Equal(first with { Unchanged = 1, Labeled = 0, Tokens = 0, Cosines = [] }, second with { Cosines = [] });
        Assert.Empty(second.Cosines);
        _ = await Skips(rig);
    }

    [Fact]
    public async Task A_new_record_starts_a_full_run()
    {
        var rig = await Finished();
        await rig.Add("docs", "docs:doc/retry.md", 12);

        _ = await RunsInFull(rig);
        _ = await Skips(rig);
    }

    [Fact]
    public async Task A_record_embedded_after_the_last_run_starts_a_full_run()
    {
        var rig = await Checkout();
        await rig.AddUnembedded("docs", "docs:doc/retry.md");
        _ = await rig.Run();
        await rig.Add("docs", "docs:doc/retry.md", 12);

        Assert.Equal(4, (await RunsInFull(rig)).Embedded);
    }

    [Fact]
    public async Task A_changed_record_starts_a_full_run_even_before_it_is_embedded_again()
    {
        var rig = await Finished();
        _ = await rig.Write("linear", "linear:issue/ENG-1", "the text is another one now", version: "v2");

        var report = await RunsInFull(rig);

        Assert.Equal((2, 1), (report.Embedded, report.Pending));
    }

    [Fact]
    public async Task A_record_whose_version_alone_changed_starts_a_full_run()
    {
        var rig = await Finished();
        _ = await rig.Write("linear", "linear:issue/ENG-1", "text of linear:issue/ENG-1", version: "v2");

        _ = await RunsInFull(rig);
    }

    [Fact]
    public async Task A_removed_record_starts_a_full_run()
    {
        var rig = await Finished();
        await rig.Remove("slack", "slack:msg/C1/3");

        Assert.Equal(2, (await RunsInFull(rig)).Embedded);
    }

    [Fact]
    public async Task A_blocked_record_starts_a_full_run()
    {
        var rig = await Finished();
        await rig.Block("slack", "slack:msg/C1/3");

        Assert.Equal(2, (await RunsInFull(rig)).Embedded);
    }

    [Fact]
    public async Task A_record_that_becomes_owner_only_starts_a_full_run()
    {
        var rig = await Finished();
        _ = await rig.Write("slack", "slack:msg/C1/3", "text of slack:msg/C1/3", audience: "owner:slack");

        Assert.Equal(2, (await RunsInFull(rig)).Embedded);
    }

    [Fact]
    public async Task A_library_root_that_opts_in_or_out_starts_a_full_run()
    {
        var rig = await Checkout();
        await rig.Add("library", "doc:harbor/plans/ferry.md", 7, audience: "repo:acme/shop");
        _ = await rig.Run();

        Assert.Equal(4, (await RunsInFull(rig, libraryRoots: ["harbor"])).Embedded);
        _ = await Skips(rig, libraryRoots: ["harbor"]);
        Assert.Equal(3, (await RunsInFull(rig)).Embedded);
    }

    public static TheoryData<string> Knobs => ["neighbours", "minCosine", "maxGroup", "minRecords", "minSources"];

    [Theory]
    [MemberData(nameof(Knobs))]
    public async Task A_changed_grouping_setting_starts_a_full_run(string knob)
    {
        var rig = await Finished();
        var defaults = new ConceptSynthesisSettings();
        var changed = knob switch
        {
            "neighbours" => defaults with { Neighbours = 9 },
            "minCosine" => defaults with { MinCosine = 0.86f },
            "maxGroup" => defaults with { MaxGroup = 21 },
            "minRecords" => defaults with { MinRecords = 3 },
            _ => defaults with { MinSources = 2 },
        };

        _ = await RunsInFull(rig, settings: changed);
        _ = await Skips(rig, settings: changed);
    }

    [Fact]
    public async Task A_group_the_token_cap_left_starts_a_full_run()
    {
        var rig = await Checkout();
        Assert.Equal(1, (await rig.Run(maxTokens: 1)).Queued);

        Assert.Equal(1, (await RunsInFull(rig)).Labeled);
        _ = await Skips(rig);
    }

    [Fact]
    public async Task A_group_a_model_outage_left_starts_a_full_run()
    {
        var rig = await Checkout();
        rig.Model.Fail = _ => ContextErrors.ModelHarnessesUnavailable.With("the model is down");
        Assert.Equal(ContextErrors.ModelHarnessesUnavailable.Code, (await rig.Run()).Code);
        rig.Model.Fail = null;

        Assert.Equal(1, (await RunsInFull(rig)).Labeled);
    }

    [Fact]
    public async Task A_group_an_unreadable_answer_left_starts_a_full_run()
    {
        var rig = await Checkout();
        rig.Answer = _ => "I cannot answer that";
        Assert.Equal(1, (await rig.Run()).Queued);
        rig.Answer = null;

        Assert.Equal(1, (await RunsInFull(rig)).Labeled);
    }

    [Fact]
    public async Task Work_left_over_under_other_settings_is_done_after_the_settings_go_back()
    {
        var rig = new SynthesisRig();
        await rig.Add("linear", "linear:issue/ENG-1", 0);
        await rig.Add("github", "github:pr/acme/shop/2", 10);
        await rig.Add("slack", "slack:msg/C1/3", 30);
        _ = await rig.Run();
        var pairs = new ConceptSynthesisSettings { MaxGroup = 2 };   // splits the third record off
        Assert.True((await rig.Run(maxTokens: 1, settings: pairs)).Queued > 0);

        // the store and the settings are the finished run's again, but the concept is the unfinished run's
        Assert.Equal(1, (await RunsInFull(rig)).Labeled);
        _ = await Skips(rig);
    }
}

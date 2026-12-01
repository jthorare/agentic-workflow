using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Diff;
using static Aw.Sindri.Tests.WorkflowDiff.DiffFixtures;

namespace Aw.Sindri.Tests.WorkflowDiff;

/// <summary>The settings of a step that differ between two revisions, with the editor's captions (#2977).</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowRevisionDiffFieldsTests
{
    [Fact]
    public void A_changed_setting_shows_the_editors_caption_and_the_old_and_new_text()
    {
        var older = Spec([Node("tick", "schedule", config: new JsonObject { ["cron"] = "0 7 * * 1-5" })]);
        var newer = Spec([Node("tick", "schedule", config: new JsonObject { ["cron"] = "0 8 * * 1-5" })]);

        var changed = Assert.Single(WorkflowRevisionDiff.Between(older, newer, Catalog).NodesChanged);

        Assert.Equal(("tick", "Schedule"), (changed.Id.Value, changed.Kind));
        Assert.Equal(new DiffField("cron", "Runs at", "0 7 * * 1-5", "0 8 * * 1-5"), Assert.Single(changed.Fields));
    }

    [Fact]
    public void A_setting_added_has_no_old_text_and_a_setting_removed_has_no_new_text()
    {
        var older = Spec([Node("tick", "schedule", config: new JsonObject { ["cron"] = "0 7 * * *", ["timezone"] = "UTC" })]);
        var newer = Spec([Node("tick", "schedule", config: new JsonObject { ["cron"] = "0 7 * * *", ["extra"] = "x" })]);

        var changed = Assert.Single(WorkflowRevisionDiff.Between(older, newer, Catalog).NodesChanged);

        Assert.Equal(2, changed.Fields.Count);
        Assert.Equal(new DiffField("extra", "extra", null, "x"), changed.Fields[0]);   // newer's settings first; a key no block field has reads as its key
        Assert.Equal(new DiffField("timezone", "Time zone", "UTC", null), changed.Fields[1]);   // then the ones only the older revision had
    }

    [Fact]
    public void A_new_title_and_a_new_failure_rule_are_fields_with_plain_captions()
    {
        var older = Spec([Node("tick", "mystery", "Old title")]);
        var newer = Spec([Node("tick", "mystery", "New title", onFailure: "continue")]);

        var changed = Assert.Single(WorkflowRevisionDiff.Between(older, newer, Catalog).NodesChanged);

        Assert.Equal(new DiffField("title", "Title", "Old title", "New title"), changed.Fields[0]);
        Assert.Equal(new DiffField("onFailure", "When it fails", null, "continue"), changed.Fields[1]);
        Assert.Equal(("New title", 2), (changed.Title, changed.Fields.Count));
    }

    [Fact]
    public void A_new_kind_shows_both_kinds_in_words()
    {
        var older = Spec([Node("start", "manual")]);
        var newer = Spec([Node("start", "schedule")]);

        var changed = Assert.Single(WorkflowRevisionDiff.Between(older, newer, Catalog).NodesChanged);

        Assert.Equal(new DiffField("type", "Kind", "When called", "Schedule"), Assert.Single(changed.Fields));
        Assert.Equal("Schedule", changed.Kind);
    }

    [Fact]
    public void A_value_that_is_not_text_reads_as_its_JSON()
    {
        var older = Spec([Node("n", "mystery", config: new JsonObject { ["limit"] = 5, ["tags"] = new JsonArray("a") })]);
        var newer = Spec([Node("n", "mystery", config: new JsonObject { ["limit"] = 6, ["tags"] = new JsonArray("a", "b") })]);

        var fields = Assert.Single(WorkflowRevisionDiff.Between(older, newer, Catalog).NodesChanged).Fields;

        Assert.Equal(new DiffField("limit", "limit", "5", "6"), fields[0]);
        Assert.Equal(new DiffField("tags", "tags", "[\"a\"]", "[\"a\",\"b\"]"), fields[1]);
    }

    [Fact]
    public void Only_the_step_whose_settings_differ_is_listed_as_changed()
    {
        var older = Spec([Node("tick", "schedule", "Morning", new JsonObject { ["cron"] = "0 7 * * *" }), Node("other", "mystery")]);
        var newer = Spec([Node("tick", "schedule", "Morning", new JsonObject { ["cron"] = "0 7 * * *" }), Node("other", "mystery", "Renamed")]);

        var diff = WorkflowRevisionDiff.Between(older, newer, Catalog);

        Assert.Equal("other", Assert.Single(diff.NodesChanged).Id.Value);
    }
}

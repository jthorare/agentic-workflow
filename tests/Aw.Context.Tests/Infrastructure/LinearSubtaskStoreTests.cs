using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Records;
using Aw.Context.Testing.Records;
using Microsoft.Extensions.Time.Testing;
using static Aw.Context.Testing.Records.LinearSideSamples;

namespace Aw.Context.Tests.Infrastructure;

/// <summary>The stored sub-issues of an issue, as a parent card counts them (#6090).</summary>
public sealed class LinearSubtaskStoreTests : IDisposable
{
    private const string Parent = "00000000-0000-0000-0000-0000000000a1";
    private const string First = "linear:issue/00000000-0000-0000-0000-0000000000b1";
    private const string Second = "linear:issue/00000000-0000-0000-0000-0000000000b2";

    private readonly RecordStoreWorld _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task The_sub_issues_of_a_named_parent_come_with_its_key_and_a_named_child_comes_alone()
    {
        await Seed();
        var store = new SqliteLinearIssueStore(_world.Database);

        var ofParent = (await store.Subtasks(["ENG-1"], Audience("linear:team-a"), Ct)).Value;
        var ofChild = (await store.Subtasks(["ENG-3"], Audience("linear:team-a"), Ct)).Value;
        var unseen = (await store.Subtasks(["ENG-1"], Audience("linear:team-b"), Ct)).Value;

        Assert.Equal([("ENG-1", "ENG-2", "completed"), ("ENG-1", "ENG-3", "canceled")], ofParent.Select(static s => (s.Parent, s.Identifier, s.StateType ?? string.Empty)));
        Assert.Equal("Title of " + First, ofParent[0].Title);
        Assert.Equal("ENG-3", Assert.Single(ofChild).Identifier);
        Assert.Empty(unseen);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_key_typed_in_lower_case_finds_the_stored_issue()
    {
        await Seed();

        var found = (await new SqliteLinearIssueStore(_world.Database).Subtasks(["eng-1"], Audience("linear:team-a"), Ct)).Value;

        Assert.Equal(["ENG-2", "ENG-3"], found.Select(static s => s.Identifier), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Titles_come_newest_first_for_the_issues_the_caller_may_see_and_no_more_than_asked()
    {
        await Seed();
        var store = new SqliteLinearIssueStore(_world.Database);

        var all = (await store.Titles(10, Audience("linear:team-a"), Ct)).Value;
        var one = (await store.Titles(1, Audience("linear:team-a"), Ct)).Value;
        var unseen = (await store.Titles(10, Audience("linear:team-b"), Ct)).Value;

        Assert.Equal(["ENG-2", "ENG-1", "ENG-3"], all.Select(static t => t.Identifier), StringComparer.Ordinal);   // newest update first
        Assert.Equal(all[0], Assert.Single(one));
        Assert.Empty(unseen);
    }

    private static RecordAudience Audience(string key) => new(new HashSet<AudienceKey> { AudienceKey.From(key) }, new HashSet<RecordKey>());

    private async Task Seed()
    {
        var store = new SqliteRecordStore(_world.Database, [new LinearRowWriter(new FakeTimeProvider(RecordSamples.Now))]);
        var fields = Fields(Ada, Todo, RecordSamples.Now.AddHours(-1));
        _ = (await store.Commit(RecordSamples.Batch(RecordSamples.Linear, 1,
            Write(Rows(fields)),
            Write(Rows(fields with { Identifier = "ENG-2", ParentId = ExternalId.From(Parent), StateType = "completed", UpdatedAt = RecordSamples.Now }), key: First),
            Write(Rows(fields with { Identifier = "ENG-3", ParentId = ExternalId.From(Parent), StateType = "canceled", UpdatedAt = RecordSamples.Now.AddHours(-2) }), key: Second)), Ct)).Value;
    }
}

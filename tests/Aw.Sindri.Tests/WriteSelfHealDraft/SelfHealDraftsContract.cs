using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

/// <summary>The contract every <see cref="ISelfHealDrafts"/> honours, run against the fake and the files.</summary>
public abstract class SelfHealDraftsContract
{
    private const string Name = "0123abcd.md";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A name of the shape <see cref="SelfHealDraft.Name"/> gives: 64 hex digits, then '.md'.</summary>
    protected static string DraftA { get; } = new string('a', 64) + ".md";

    /// <summary>A second draft name.</summary>
    protected static string DraftB { get; } = new string('b', 64) + ".md";

    /// <summary>The drafts under test.</summary>
    protected abstract ISelfHealDrafts Drafts { get; }

    /// <summary>The draft's text as stored, or null when there is none.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The text.</returns>
    protected abstract string? Read(string name);

    /// <summary>Moves the time a later write would carry forward (the fake's clock; the files' own clock needs nothing).</summary>
    protected virtual void Later()
    {
    }

    [Fact]
    public async Task A_first_save_writes_the_draft_and_says_so()
    {
        var saved = await Drafts.Save(Name, "body one\n", Token);

        Assert.True(saved.Value.Created);
        Assert.EndsWith("/" + Name, saved.Value.Path, StringComparison.Ordinal);
        Assert.Equal("body one\n", Read(Name));
    }

    [Fact]
    public async Task A_second_save_of_the_same_name_keeps_the_first_text()
    {
        var first = await Drafts.Save(Name, "body one\n", Token);
        var second = await Drafts.Save(Name, "body two\n", Token);

        Assert.False(second.Value.Created);
        Assert.Equal(first.Value.Path, second.Value.Path);
        Assert.Equal("body one\n", Read(Name));
    }

    [Fact]
    public async Task No_folder_yet_is_no_drafts()
    {
        var status = await Drafts.Status(Token);

        Assert.Equal((0, null, false), (status.Count, status.NewestAt, status.Unreadable));
        Assert.EndsWith("self-heal/drafts", status.Folder, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_status_counts_the_drafts_and_carries_the_newest_ones_time()
    {
        _ = await Drafts.Save(DraftA, "one\n", Token);
        _ = await Drafts.Save(DraftB, "two\n", Token);

        var status = await Drafts.Status(Token);

        Assert.Equal((2, false), (status.Count, status.Unreadable));
        _ = Assert.NotNull(status.NewestAt);
    }

    [Fact]
    public async Task A_file_that_is_not_a_draft_is_not_counted()
    {
        _ = await Drafts.Save(DraftA, "one\n", Token);
        _ = await Drafts.Save("notes.md", "mine\n", Token);
        _ = await Drafts.Save(DraftB + ".tmp-4242", "half\n", Token);

        var status = await Drafts.Status(Token);

        Assert.Equal(1, status.Count);
    }

    [Fact]
    public async Task A_second_save_of_the_same_draft_does_not_move_the_newest_time()
    {
        _ = await Drafts.Save(DraftA, "one\n", Token);
        var first = await Drafts.Status(Token);
        Later();
        _ = await Drafts.Save(DraftA, "one\n", Token);

        var second = await Drafts.Status(Token);

        Assert.Equal(first, second);
    }
}

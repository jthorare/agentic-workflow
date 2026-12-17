using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

/// <summary>The contract every <see cref="ISelfHealDrafts"/> honours, run against the fake and the files.</summary>
public abstract class SelfHealDraftsContract
{
    private const string Name = "0123abcd.md";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The drafts under test.</summary>
    protected abstract ISelfHealDrafts Drafts { get; }

    /// <summary>The draft's text as stored, or null when there is none.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The text.</returns>
    protected abstract string? Read(string name);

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
}

using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Building an issue's comment threads from the comments' parent ids (boards spec D5).</summary>
[Lane(TestLane.Unit)]
public sealed class LinearThreadsTests
{
    private static readonly DateTimeOffset _start = DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);

    private static LinearComment Comment(string id, int minute, string? parent = null) =>
        new(id, new LinearPerson("u1", "Sam Lee"), _start.AddMinutes(minute), "Body of " + id, Sindri: false, parent);

    private static string Shape(IReadOnlyList<LinearThread> threads) =>
        string.Join(" | ", threads.Select(t => $"{t.RootId}{(t.Head is null ? "?" : string.Empty)}[{string.Join(',', t.Replies.Select(r => r.Id))}]"));

    [Fact]
    public void A_comment_without_a_parent_starts_a_thread_and_threads_are_newest_first()
    {
        var threads = LinearThreads.Build([Comment("a", 1), Comment("c", 3), Comment("b", 2)]);

        Assert.Equal("c[] | b[] | a[]", Shape(threads));
    }

    [Fact]
    public void Replies_sit_under_their_parent_oldest_first_whatever_order_they_arrive_in()
    {
        var threads = LinearThreads.Build([Comment("r2", 9, "a"), Comment("b", 5), Comment("r1", 4, "a"), Comment("a", 1)]);

        Assert.Equal("b[] | a[r1,r2]", Shape(threads));
    }

    [Fact]
    public void A_reply_to_a_reply_joins_the_thread_of_the_first_comment()
    {
        var threads = LinearThreads.Build([Comment("a", 1), Comment("r1", 2, "a"), Comment("r2", 3, "r1")]);

        Assert.Equal("a[r1,r2]", Shape(threads));
    }

    [Fact]
    public void Replies_to_a_comment_that_was_not_read_form_a_thread_without_a_head_that_still_names_the_parent()
    {
        var threads = LinearThreads.Build([Comment("r1", 2, "old"), Comment("r2", 3, "old"), Comment("b", 1)]);

        Assert.Equal("old?[r1,r2] | b[]", Shape(threads));
    }

    [Fact]
    public void An_empty_parent_id_is_no_parent()
    {
        var threads = LinearThreads.Build([Comment("a", 1, string.Empty)]);

        Assert.Equal("a[]", Shape(threads));
    }

    [Fact]
    public void Parents_that_point_at_each_other_end_as_threads_of_their_own_and_the_same_id_twice_counts_once()
    {
        var threads = LinearThreads.Build([Comment("a", 1, "b"), Comment("b", 2, "a"), Comment("b", 2, "a"), Comment("s", 3, "s")]);

        Assert.Equal("s[] | b[] | a[]", Shape(threads));
    }

    [Fact]
    public void No_comments_are_no_threads() => Assert.Empty(LinearThreads.Build([]));
}

namespace Aw.Kernel.Tests;

/// <summary>The store behind conditional requests (#7044): one sign-in, one address, a size limit.</summary>
[Trait("Lane", "unit")]
public sealed class KeptAnswersTests
{
    private static KeptAnswer<string> Answer(string value, long bytes = 10) => new($"\"{value}\"", value, bytes);

    private static KeptAnswers<string> Store(params string[] addresses)
    {
        var store = new KeptAnswers<string>(maxBytes: 30, maxAnswerBytes: 20);
        _ = store.Find("me", "none");
        foreach (var address in addresses)
        {
            store.Keep("me", address, Answer(address));
        }

        return store;
    }

    private static string Values(KeptAnswers<string> store, params string[] addresses) => string.Join(' ', addresses.Select(address => store.Find("me", address)?.Value ?? "none"));

    [Fact]
    public void An_answer_is_found_only_under_its_own_address()
    {
        var store = Store("a");

        Assert.Equal("a", store.Find("me", "a")?.Value);
        Assert.Null(store.Find("me", "b"));
    }

    [Fact]
    public void Another_sign_in_empties_the_store_for_good()
    {
        var store = Store("a");

        Assert.Null(store.Find("you", "a"));
        Assert.Null(store.Find("me", "a"));
    }

    [Fact]
    public void An_answer_that_arrives_after_the_sign_in_changed_is_not_kept()
    {
        var store = Store();
        _ = store.Find("you", "a");

        store.Keep("me", "a", Answer("late"));

        Assert.Null(store.Find("you", "a"));
        Assert.Null(store.Find("me", "a"));
    }

    [Fact]
    public void Past_the_limit_the_longest_unused_answer_goes_first()
    {
        var store = Store("a", "b", "c");
        _ = store.Find("me", "a");

        store.Keep("me", "d", Answer("d"));

        Assert.Null(store.Find("me", "b"));
        Assert.Equal("a c d", Values(store, "a", "c", "d"));
    }

    [Fact]
    public void An_answer_takes_the_place_of_the_one_before_it_and_its_room()
    {
        var store = Store("a", "b", "c");

        store.Keep("me", "a", Answer("new"));

        Assert.Equal("new b c", Values(store, "a", "b", "c"));
    }

    [Fact]
    public void An_answer_over_its_own_limit_is_not_kept_and_the_old_one_goes()
    {
        var store = Store("a", "b");

        store.Keep("me", "a", Answer("large", bytes: 21));

        Assert.Null(store.Find("me", "a"));
        Assert.Equal("b", store.Find("me", "b")?.Value);
    }

    [Fact]
    public void A_dropped_answer_is_gone_but_not_on_the_word_of_an_old_sign_in()
    {
        var store = Store("a", "b");

        store.Drop("me", "a");
        store.Drop("you", "b");

        Assert.Null(store.Find("me", "a"));
        Assert.Equal("b", store.Find("me", "b")?.Value);
    }
}

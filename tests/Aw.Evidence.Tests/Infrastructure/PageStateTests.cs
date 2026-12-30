using Aw.Kernel.Testing;

namespace Aw.Evidence.Tests.Infrastructure;

/// <summary>The session says what the page came with, for every page it opened since the last look.</summary>
[Lane(TestLane.Heavy)]
[Collection(SharedBrowser.Name)]
public sealed class PageStateTests(BrowserFixture fixture)
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_error_page_is_a_problem_until_the_browser_has_left_it()
    {
        await using var session = await fixture.OpenAsync();
        Assert.Null((await session.PageStateAsync(Token)).Status);

        _ = await session.GotoAsync("/", _wait, Token);
        var good = await session.PageStateAsync(Token);
        Assert.Equal((200, null), (good.Status, good.Problem));

        _ = await session.GotoAsync("/no-such-page", _wait, Token);
        Assert.Equal("the page answered 404", (await session.PageStateAsync(Token)).Problem);
        Assert.Equal("the page answered 404", (await session.PageStateAsync(Token)).Problem);

        _ = await session.GotoAsync("/", _wait, Token);
        Assert.Equal("the page answered 404", (await session.PageStateAsync(Token)).Problem);
        Assert.Null((await session.PageStateAsync(Token)).Problem);
    }
}

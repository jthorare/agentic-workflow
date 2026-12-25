using System.Net;
using Aw.Kernel;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The contract (<see cref="SindriApiContract"/>, continued): GET /sindri/home paging, unknown cursor fallback and errors, fake and client alike.</summary>
public abstract partial class SindriApiContract
{
    private const string HomeCursor = "gh:ready:jthorare/agentic-workflow#3101";

    [Fact]
    public async Task Home_pages_by_cursor_and_starts_at_the_first_page_for_an_unknown_cursor()
    {
        var server = new FakeSindriApi
        {
            HomeFirstPage = RouteAnswer.Api("home", "after-cursor"),
            HomePagesAfter = { [HomeCursor] = RouteAnswer.Api("home", "fixture") },
        };
        var api = Reach(server);

        var first = (await api.Home(_api, after: null, Token)).Value;
        var second = (await api.Home(_api, first.Cursor, Token)).Value;
        var unknown = (await api.Home(_api, "gh:pr:acme/app#9999", Token)).Value;

        Expect.Equal((2, HomeCursor), (first.NeedsYou.Count, first.Cursor));
        Expect.Equal((6, null), (second.NeedsYou.Count, second.Cursor));
        Expect.Equal((2, HomeCursor), (unknown.NeedsYou.Count, unknown.Cursor));
        Expect.Sequence([null, HomeCursor, "gh:pr:acme/app#9999"], server.HomeReads);
    }

    [Fact]
    public async Task HomeMinion_pages_by_cursor_and_starts_at_the_first_page_for_an_unknown_cursor()
    {
        var server = new FakeSindriApi
        {
            HomeMinionFirstPage = RouteAnswer.Api("home", "after-cursor"),
            HomeMinionPagesAfter = { [HomeCursor] = RouteAnswer.Api("home", "empty") },
        };
        var api = Reach(server);

        var first = (await api.HomeMinion(_api, after: null, Token)).Value;
        var second = (await api.HomeMinion(_api, first.Cursor, Token)).Value;
        var unknown = (await api.HomeMinion(_api, "lane:recycle:missing", Token)).Value;

        Expect.Equal((2, HomeCursor), (first.NeedsYou.Count, first.Cursor));
        Expect.Equal((0, null), (second.NeedsYou.Count, second.Cursor));
        Expect.Equal((2, HomeCursor), (unknown.NeedsYou.Count, unknown.Cursor));
        Expect.Sequence([null, HomeCursor, "lane:recycle:missing"], server.HomeMinionReads);
    }

    [Fact]
    public async Task Home_answers_refusal_unreachable_and_unreadable_the_same_way()
    {
        var refused = Reach(new FakeSindriApi { Refusal = A.NoTokenRefusal });
        var expected = new Error(A.NoTokenRefusal.Code, ErrorKind.Forbidden, A.NoTokenRefusal.Detail);
        Expect.Equal(expected, (await refused.Home(_api, after: null, Token)).Error);
        Expect.Equal(expected, (await refused.HomeMinion(_api, after: null, Token)).Error);

        var down = new FakeSindriApi();
        down.GoDown();
        var unreachable = Reach(down);
        Expect.Equal("SND-UI-002", (await unreachable.Home(_api, after: null, Token)).Error.Code);
        Expect.Equal("SND-UI-002", (await unreachable.HomeMinion(_api, after: null, Token)).Error.Code);

        var odd = new RouteAnswer(HttpStatusCode.InternalServerError, "boom");
        var unreadable = Reach(new FakeSindriApi { HomeFirstPage = odd, HomeMinionFirstPage = odd });
        Expect.Equal("SND-UI-003", (await unreadable.Home(_api, after: null, Token)).Error.Code);
        Expect.Equal("SND-UI-003", (await unreadable.HomeMinion(_api, after: null, Token)).Error.Code);
    }
}

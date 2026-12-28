using Aw.Kernel.Json;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card whose repo folder was moved keeps the message and asks for no start until the folder is back (#6964).</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData(null, "/src/app", FolderReach.Gone, "The folder /src/app is missing")]
    [InlineData(null, "/src/app", FolderReach.Unreadable, "Sindri can't read the folder /src/app")]
    [InlineData("/old/app", "/old/app", FolderReach.Gone, "The folder /old/app where this agent worked is missing")]
    public async Task A_resume_waits_without_a_request_while_the_folder_cannot_be_used(string? ranIn, string lost, FolderReach reach, string note)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app"), Folder = ranIn });
        await Repos(w, "app");
        _ = w.Folders.Reaching(lost, reach);

        var told = await waker.Handle(Wake(Second, text: "second words"), Token);
        for (var turn = 0; turn < 5; turn++)
        {
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        }

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        _ = Assert.Single(await Requests(w));
        var waiting = Assert.Single((await first.Seat()).Value.Waiting);
        Assert.Contains(note, waiting.Note, StringComparison.Ordinal);

        _ = w.Folders.Reaching(lost, FolderReach.Present);
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal((LaunchId?)asked.Launch, (await Requests(w))[^1].Resumes);
    }

    [Fact]
    public async Task Changing_the_repos_path_leaves_the_card_asking_for_the_old_folder()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app"), Folder = "/src/app" });
        await Repos(w, "app");
        _ = w.Folders.Reaching("/src/app", FolderReach.Gone);
        _ = await waker.Handle(Wake(Second, text: "second words"), Token);
        var before = (await first.Seat()).Value.Waiting.Select(w => w.Note).ToList();

        var moved = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/new/app")])).Value;
        _ = await w.Slice.Profiles.Save(new LoadedProfile(moved, ProfileHashing.Of(AwJson.Serialize(moved, SliceHarness.Json)), "/home/profile.yaml"), Token);
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.All(before, note => Assert.DoesNotContain("settings", note, StringComparison.Ordinal));
        _ = Assert.Single(await Requests(w));
        Assert.All((await first.Seat()).Value.Waiting, waiting => Assert.Contains("put it back", waiting.Note, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_waiting_reply_names_the_missing_folder_that_the_cards_seat_found()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app"), Folder = "/src/app" });
        await Repos(w, "app");
        _ = w.Folders.Reaching("/src/app", FolderReach.Gone);
        _ = await waker.Handle(Wake(Second, text: "second words"), Token);

        var replies = await first.Replies();
        var shown = CardWakeSentences.WithReasons(replies, (await first.Seat()).Value);

        // why: the seat, its folder check and the reply reader are the real ones, so this fails when the seat's reason and the rows stop fitting (issue 7026)
        const string general = "Waiting, no agent runs. You can take the message back.";
        const string folder = "The folder /src/app is missing, so put it back and the agent comes back by itself. Your message waits.";
        Assert.Equal([(First, general), (Second, general)], Rows(replies));
        Assert.Equal([(First, folder), (Second, folder)], Rows(shown));

        static (string Request, string Note)[] Rows(CardReplyState state) => [.. state.Waiting!.Select(static row => (row.ReplyId.Value, row.Note))];   // why: two messages wait
    }

    private sealed partial record World
    {
        public FakeRepoCheckouts Folders { get; } = new();
    }
}

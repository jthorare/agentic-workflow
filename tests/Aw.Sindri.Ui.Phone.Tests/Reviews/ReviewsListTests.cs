using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Reviews;

[Lane(TestLane.Unit)]
public sealed class ReviewsListTests
{
    private readonly ReviewsRig _rig = new();

    private IEnumerable<string> Ids => _rig.Tab.Lines.OfType<PhoneReviewRow>().Select(static r => r.Id);

    [Fact]
    public void Each_queue_holds_its_own_and_a_repo_narrows_it() => UiPump.Run(async () =>
    {
        _rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([ReviewsRig.Row("acme/shop", 1), ReviewsRig.Row("acme/print", 7)], [ReviewsRig.Row("acme/shop", 9)]));
        await _rig.Tab.Load();
        Assert.Equal(["acme/shop#1", "acme/print#7"], Ids, StringComparer.Ordinal);
        Assert.Equal("2", _rig.Tab.Badge);
        Assert.Equal(["Waiting on you 2", "Yours 1"], _rig.Tab.Queues.Select(static q => q.Label), StringComparer.Ordinal);
        Assert.Equal(["All repos", "print", "shop"], _rig.Tab.Repos.Select(static r => r.Label), StringComparer.Ordinal);

        await _rig.Tab.Repos[1].Open.Run();
        Assert.Equal(["acme/print#7"], Ids, StringComparer.Ordinal);
        Assert.True(_rig.Tab.Repos[1].IsOn);

        // The chosen repo's last one goes: the others show again.
        _rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([ReviewsRig.Row("acme/shop", 1)], [ReviewsRig.Row("acme/shop", 9)]));
        await _rig.Tab.Load();
        Assert.Equal(["acme/shop#1"], Ids, StringComparer.Ordinal);

        await _rig.Tab.Queues[1].Open.Run();
        Assert.Equal(["acme/shop#9"], Ids, StringComparer.Ordinal);
        Assert.Empty(_rig.Tab.Repos);
    });

    [Fact]
    public void A_failed_read_keeps_the_rows_and_a_retry_clears_the_problem() => UiPump.Run(async () =>
    {
        await _rig.Tab.Load();
        var row = _rig.Tab.Lines.OfType<PhoneReviewRow>().First();
        _rig.Sindri.Drop(ReviewsRig.List);
        await _rig.Tab.Load();
        Assert.NotNull(_rig.Tab.Problem);
        Assert.Same(row, _rig.Tab.Lines.OfType<PhoneReviewRow>().First());

        _rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([]));
        await _rig.Tab.Reload.Run();
        Assert.Null(_rig.Tab.Problem);
        Assert.Equal("No open pull requests", _rig.Tab.Empty);
        Assert.Null(_rig.Tab.Badge);
    });

    [Fact]
    public void An_older_Sindri_is_told_apart_from_an_empty_list() => UiPump.Run(async () =>
    {
        _rig.Sindri.On(ReviewsRig.List, "{}", HttpStatusCode.NotFound);
        await _rig.Tab.Load();
        Assert.Equal("Update Sindri on Studio to use Reviews.", _rig.Tab.Problem);
        Assert.Null(_rig.Tab.Empty);
    });

    [Fact]
    public void The_login_is_saved_only_after_the_owner_check() => UiPump.Run(async () =>
    {
        const string save = "POST /sindri/reviews/login";
        _rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([], prompt: """{"code":"SND-REVIEW-001","text":"Who are you?","suggested":"dana"}"""));
        _rig.Sindri.On(save, """{"login":"dana"}""");
        await _rig.Tab.Load();
        Assert.True(_rig.Tab.AsksLogin);
        Assert.Equal("dana", _rig.Tab.Login.Login);

        _rig.Owner.Passes = false;
        await _rig.Tab.Login.Save.Run();
        Assert.Equal(0, _rig.Count(save));
        Assert.Equal("Not confirmed. Nothing was sent.", _rig.Tab.Login.Problem);

        _rig.Owner.Passes = true;
        _rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([ReviewsRig.Row("acme/shop", 1)]));
        await _rig.Tab.Login.Save.Run();
        Assert.Equal(1, _rig.Count(save));
        Assert.Contains("Touch ID", _rig.Owner.Reasons[^1], StringComparison.Ordinal);
        Assert.False(_rig.Tab.AsksLogin);
        Assert.Equal(["acme/shop#1"], Ids, StringComparer.Ordinal);
    });

    [Fact]
    public void Another_tab_opens_a_pull_request_that_is_in_no_queue() => UiPump.Run(async () =>
    {
        await _rig.Tab.Load();
        _rig.Sindri.On("GET /sindri/reviews/acme/shop/42", ReviewsRig.PageOf(42, ReviewsRig.Old));
        _rig.Context.OpenReview("acme/shop", 42);
        await _rig.Pull.Load();
        Assert.Equal("Change 42", _rig.Pull.Title);
        Assert.True(_rig.Tab.Panes.IsPage);
        Assert.Equal("acme/shop#42", Ids.First());
        Assert.Equal(["tab Reviews"], _rig.Went, StringComparer.Ordinal);

        // A new read of the list doesn't take it away.
        await _rig.Tab.Load();
        Assert.Equal("acme/shop#42", _rig.Pull.Id);
    });

    [Fact]
    public void Another_tab_opens_one_of_the_owners_own_in_its_queue() => UiPump.Run(async () =>
    {
        _rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([ReviewsRig.Row("acme/shop", 1)], [ReviewsRig.Row("acme/shop", 2)]));
        await _rig.Tab.Load();
        _rig.Context.OpenReview("acme/shop", 2);
        Assert.True(_rig.Tab.Queues[1].IsOn);
        Assert.Equal("acme/shop#2", _rig.Pull.Id);
        Assert.Equal(["acme/shop#2"], Ids, StringComparer.Ordinal);
    });
}

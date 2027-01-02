using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6830: the "Link branch" row of the card detail panel, with the keyboard and with a press.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardLinkBranchViewTests
{
    private const string Refused = "branch:acme/app:work/link-branch is linked to the card crd_9, which is other work. Nothing was merged: the conflict is on the card crd_1 (sindri board card show crd_1).";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Enter_links_the_branch_shows_it_and_moves_focus_to_Notes() => OnPanel(async (window, _) =>
    {
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Links = [new CardLinkView("branch", "acme/app:work/link-branch")] };
        Type(window, "work/link-branch");
        Press(window, PhysicalKey.Enter);
        await Until(window, () => !Named<StackPanel>(window, "DetailBranchSection").IsEffectivelyVisible);
        FrameFile.Save(window, "link-branch-linked");

        Assert.Equal(new LinkBoardCardBody("crd_1", "branch", "acme/app:work/link-branch", Primary: false), Assert.Single(_server.LinkedCards));
        Assert.True(Named<Grid>(window, "DetailBranchRow").IsEffectivelyVisible);
        Assert.Equal("acme/app:work/link-branch", Named<TextBlock>(window, "DetailBranchValue").Text);
        Assert.Same(Named<TextBox>(window, "DetailNotesBox"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task A_refusal_stands_at_the_field_and_the_focus_goes_back_to_the_text() => OnPanel(window =>
    {
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, Refused);
        Type(window, "work/link-branch");
        Assert.True(Named<Button>(window, "DetailBranchLink").Focus(NavigationMethod.Tab));
        Press(window, PhysicalKey.Space);
        FrameFile.Save(window, "link-branch-refused");

        var box = Named<TextBox>(window, "DetailBranchBox");
        Assert.Equal(("work/link-branch", Refused), (box.Text, Named<TextBlock>(window, "DetailBranchNote").Text));
        Assert.True(Named<TextBlock>(window, "DetailBranchNote").IsEffectivelyVisible);
        Assert.Same(box, window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task While_the_link_is_sent_the_text_cannot_change_and_the_button_is_off() => OnPanel(async (window, hub) =>
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        Type(window, "work/link-branch");
        var (box, button) = (Named<TextBox>(window, "DetailBranchBox"), Named<Button>(window, "DetailBranchLink"));
        Assert.True(button.Focus(NavigationMethod.Tab));
        Press(window, PhysicalKey.Space);
        FrameFile.Save(window, "link-branch-refused");

        Assert.Equal((true, false), (box.IsReadOnly, button.IsEffectivelyEnabled));
        answer.SetResult();
        await Until(window, () => !hub.IsSendingBranch && ReferenceEquals(box, window.FocusManager?.GetFocusedElement()));
        Assert.False(box.IsReadOnly);
    });

    [Fact]
    public Task The_focus_goes_to_Notes_when_a_newer_read_draws_the_link_later() => OnPanel(async (window, hub) =>
    {
        Type(window, "work/link-branch");
        Press(window, PhysicalKey.Enter);
        var box = Named<TextBox>(window, "DetailBranchBox");
        await Until(window, () => ReferenceEquals(box, window.FocusManager?.GetFocusedElement()));
        Assert.StartsWith("The branch is linked.", Named<TextBlock>(window, "DetailBranchNote").Text, StringComparison.Ordinal);

        _server.CardReplies = FakeSindriApi.NoAgentRead with { Links = [new CardLinkView("branch", "acme/app:work/link-branch")] };
        await hub.LoadReplies(Token);
        await Until(window, () => ReferenceEquals(Named<TextBox>(window, "DetailNotesBox"), window.FocusManager?.GetFocusedElement()));
        Assert.False(Named<StackPanel>(window, "DetailBranchSection").IsEffectivelyVisible);
    });

    [Fact]
    public Task Text_that_is_no_branch_says_so_at_the_field() => OnPanel(window =>
    {
        Type(window, "the login one");
        Press(window, PhysicalKey.Enter);
        FrameFile.Save(window, "link-branch-unread");

        Assert.Empty(_server.LinkedCards);
        Assert.StartsWith("This is no branch", Named<TextBlock>(window, "DetailBranchNote").Text, StringComparison.Ordinal);
        Assert.Same(Named<TextBox>(window, "DetailBranchBox"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task Link_branch_sits_beside_Link_issue_and_Link_pull_request_and_stays_off_until_typed() => OnPanel(static window =>
    {
        Assert.True(Named<StackPanel>(window, "DetailIssueSection").IsEffectivelyVisible);
        Assert.True(Named<StackPanel>(window, "DetailPrSection").IsEffectivelyVisible);
        Assert.True(Named<StackPanel>(window, "DetailBranchSection").IsEffectivelyVisible);
        Assert.Equal("Link branch", Named<Button>(window, "DetailBranchLink").Content);
        Assert.False(Named<Button>(window, "DetailBranchLink").IsEffectivelyEnabled);
        Type(window, "work/link-branch");
        Assert.True(Named<Button>(window, "DetailBranchLink").IsEffectivelyEnabled);
    });

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Type(Window window, string text)
    {
        Assert.True(Named<TextBox>(window, "DetailBranchBox").Focus(NavigationMethod.Tab));
        window.KeyTextInput(text);
        Settle(window);
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    // the answers come back from another thread, so the check waits for the window to settle (5 s at most)
    private static async Task Until(Window window, Func<bool> holds)
    {
        for (var i = 0; i < 250 && !holds(); i++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.True(holds());
    }

    private static ComposedBoardView Board()
    {
        var served = BoardSamples.Card("crd_1", "In Progress", "Fix the login");
        return BoardSamples.Board([served], [], leftBehind: 0, github: null);
    }

    private Task OnPanel(Action<Window> body) => OnPanel((window, _) =>
    {
        body(window);
        return Task.CompletedTask;
    });

    private async Task OnPanel(Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardLinkBranchViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(Board());
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardCardDetailPanel { DataContext = hub }, Width = 400, Height = 860 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                await hub.LoadReplies(Token);
                hub.ShowDetailPropertiesTab();
                Settle(window);
                FrameFile.Save(window, "link-branch");
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}

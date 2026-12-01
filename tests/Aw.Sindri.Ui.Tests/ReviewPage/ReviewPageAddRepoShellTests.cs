using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Setup;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Add this repo in the real shell (#3065): the page asks the window's folder chooser, not a stand-in that never answers.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageAddRepoShellTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
    private readonly FakeFolderPicker _folders = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Add_this_repo_asks_the_windows_folder_chooser_and_adds_the_folder() => UiThread.Run(async () =>
    {
        _records.Write(A.Record());
        _server.ReviewPageAnswer = RouteAnswer.Problem("reviews-pr", "not-synced");
        _folders.Queue("/home/me/other");
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), window: WindowPorts.None with { Folders = _folders });
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await ShellWait.Until(shell, () => shell.ReviewPage.State == ReviewPageState.NotSynced, Token);

        await shell.ReviewPage.AddRepo(Token);

        Assert.Equal([new AddRepoRequest("/home/me/other")], _server.AddedRepos);
        _ = Assert.Single(_folders.Asked);
    }, Token);
}

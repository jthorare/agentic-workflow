using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Shared shell test harness for Projects shell and palette tests (#2964).</summary>
internal sealed class ProjectsShellFixture
{
    private readonly InMemoryEndpointRecords _records = new();

    internal FakeSindriApi Server { get; } = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty"), SessionAnswer = RouteAnswer.Api("sessions", "empty") };

    internal FakeLauncher Launcher { get; } = new();

    internal async Task<ShellViewModel> Shell(CancellationToken token)
    {
        _records.Write(A.Record());
        var window = WindowPorts.None with { Launcher = Launcher };
        var shell = new ShellViewModel(_records, Server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), motion: null, window);
        await shell.Restore(token);
        _ = shell.Run(token);
        await Until(() => shell.State == ShellState.Normal, token);
        return shell;
    }

    internal async Task<ShellViewModel> OnProjects(CancellationToken token)
    {
        var shell = await Shell(token);
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(() => !shell.Projects.IsLoading, token);
        return shell;
    }

    internal static async Task Until(Func<bool> condition, CancellationToken token)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, token);
        }

        Assert.True(condition());
    }
}

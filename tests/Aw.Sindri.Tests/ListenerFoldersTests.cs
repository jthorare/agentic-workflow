using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Views;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests;

/// <summary>
/// Serve's extra listeners watch no folder of the working directory (issue 7149): serve that ran in a home folder with
/// hundreds of worktrees spent minutes adding watches, and every start of the Mate waited for it.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class ListenerFoldersTests
{
    private const int Folders = 400;

    // why: the host's own watches (the profile, the notes) may come while the test runs, but never one per folder
    private const int Allowed = Folders / 4;

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public Task The_mate_forwarder_watches_no_folder_of_the_working_directory() =>
        AddsNoWatches(static async (app, _, check, ct) =>
        {
            var port = await app.Services.GetRequiredService<IMateForwarder>().EnsureStarted(ct);

            Assert.False(port.IsError);
            check();
        }, TestContext.Current.CancellationToken);

    private static async Task AddsNoWatches(Func<WebApplication, string, Action, CancellationToken, Task> listen, CancellationToken ct)
    {
        if (!Directory.Exists("/proc/self/fdinfo"))
        {
            Assert.Skip("inotify watches are counted through /proc, which only Linux has");
        }

        using var home = new TempHome();
        using var many = new TempHome();
        for (var i = 0; i < Folders; i++)
        {
            _ = Directory.CreateDirectory(Path.Combine(many.Path, i.ToString(CultureInfo.InvariantCulture)));
        }

        await using var app = LoopbackBinding.Build([], n => string.Equals(n, "AW_SINDRI_HOME", StringComparison.Ordinal) ? home.Path : null, RealTime.Clock);
        _ = Pipeline.Configure(app);
        await app.StartAsync(ct);
        await BuiltViews.Wait(app.Services, ct);
        var folder = Environment.CurrentDirectory;
        Environment.CurrentDirectory = many.Path;
        try
        {
            var before = Watches();
            var isChecked = false;

            await listen(app, home.Path, Check, ct);

            Assert.True(isChecked);

            void Check()
            {
                isChecked = true;
                var added = Watches() - before;
                Assert.True(added < Allowed, string.Create(CultureInfo.InvariantCulture, $"the listener added {added} watches with {Folders} folders under the working directory"));
            }
        }
        finally
        {
            Environment.CurrentDirectory = folder;
        }
    }

    /// <summary>How many files and folders this process watches through inotify.</summary>
    private static int Watches()
    {
        var count = 0;
        foreach (var descriptor in Directory.EnumerateFiles("/proc/self/fdinfo"))
        {
            try
            {
                count += File.ReadLines(descriptor).Count(static line => line.StartsWith("inotify wd:", StringComparison.Ordinal));
            }
            catch (IOException)
            {
                // boundary: the descriptor closed between the listing and the read
            }
        }

        return count;
    }
}

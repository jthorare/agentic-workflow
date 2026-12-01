using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>The Files view after a map is published (#3675): it reads again, an old error goes, and no refusal quotes a command line.</summary>
[Lane(TestLane.Unit)]
public sealed class FileMapPublishTests
{
    private static readonly Uri _api = new("http://127.0.0.1:1/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer NoMap() => RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-CONTEXT-030", "There is no map yet (fix: sindri context map import <file>)");

    private static FileMapViewModel Files(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new FileMapViewModel(new ContextPorts(api, () => _api, clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    [Fact]
    public async Task A_refusal_for_no_map_says_it_in_plain_words_with_no_command()
    {
        var files = Files(new FakeSindriApi { FileMapAnswer = NoMap() });

        await files.Load(path: null, Token);

        Assert.True(files.HasProblem);
        Assert.Equal(Labels.ContextProblem("SND-CONTEXT-030", message: string.Empty), files.Problem);
        Assert.DoesNotContain("sindri context", files.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_a_first_run_the_refusal_says_the_map_is_still_building_with_the_progress_the_page_knows()
    {
        var files = Files(new FakeSindriApi { FileMapAnswer = NoMap() });
        files.BuildingLine = () => "The map is still building · 2 of 5 sources";

        await files.Load(path: null, Token);

        Assert.Equal("The map is still building · 2 of 5 sources", files.Problem);
    }

    [Fact]
    public async Task A_map_published_after_the_refusal_is_read_again_and_the_error_goes()
    {
        var api = new FakeSindriApi { FileMapAnswer = NoMap() };
        var files = Files(api);
        await files.Load(path: null, Token);
        api.FileMapAnswer = null;

        await files.Refresh(_api, Token);

        Assert.False(files.HasProblem);
        Assert.Equal(string.Empty, files.Problem);
        Assert.True(files.HasRows);
    }

    [Fact]
    public async Task A_newer_map_version_reads_the_folder_again_and_the_same_version_does_not()
    {
        var api = new FakeSindriApi();
        var files = Files(api);
        await files.Load(path: null, Token);
        var reads = api.FileMapQueries.Count;

        await files.Refresh(_api, Token);
        Assert.Equal(reads, api.FileMapQueries.Count);

        api.MapStatusAnswer = api.MapStatusAnswer with { Body = api.MapStatusAnswer.Body.Replace("\"number\": 1", "\"number\": 2", StringComparison.Ordinal).Replace("\"number\":1", "\"number\":2", StringComparison.Ordinal) };
        await files.Refresh(_api, Token);

        Assert.Equal(reads + 1, api.FileMapQueries.Count);
    }
}

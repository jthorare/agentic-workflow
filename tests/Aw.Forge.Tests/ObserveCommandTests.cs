using Aw.Forge.Core.Ports;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Host;
using Aw.Forge.Host.Commands;
using Aw.Kernel.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Forge.Tests;

/// <summary>The 'observe' command (issue 5222, PR 1) over the file forge: prints the strict observation; reads only.</summary>
public sealed class ObserveCommandTests : IDisposable
{
    private readonly DirectoryInfo _state = Directory.CreateTempSubdirectory("aw-forge-observe-");

    public void Dispose() => _state.Delete(recursive: true);

    [Fact, Trait("Lane", "unit")]
    public async Task Observe_prints_the_reading_and_writes_nothing()
    {
        await using var provider = Provider();
        var forge = provider.GetRequiredService<IForge>();
        var pull = (await forge.OpenPull(new OpenPullRequest(new ForgeRepo("forge.test", "acme", "widgets"), "feature/observe", "main", new string('a', 40), "T", "B", Draft: true), TestContext.Current.CancellationToken)).Value;
        var before = await File.ReadAllTextAsync(WorldFile(), TestContext.Current.CancellationToken);

        var exit = await Run(provider, "observe", pull.Link);

        Assert.Equal(0, exit);
        Assert.Equal(before, await File.ReadAllTextAsync(WorldFile(), TestContext.Current.CancellationToken));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Observe_of_a_missing_pull_request_exits_1()
    {
        await using var provider = Provider();

        var exit = await Run(provider, "observe", "https://forge.test/acme/widgets/pull/99");

        Assert.Equal(1, exit);
    }

    private string WorldFile() => Directory.EnumerateFiles(_state.FullName, "*.json", SearchOption.AllDirectories).Single();

    private ServiceProvider Provider() =>
        Composition.Compose(new ServiceCollection(), name => name switch { "AW_STATE_DIR" => _state.FullName, "AW_FORGE_ADAPTER" => "file", _ => null }, new FakeTimeProvider())
            .BuildServiceProvider();

    private static Task<int> Run(ServiceProvider provider, params string[] args) =>
        CommandTable.Run(args, provider, AwJson.CreateOptions(ForgeJsonContext.Default));
}

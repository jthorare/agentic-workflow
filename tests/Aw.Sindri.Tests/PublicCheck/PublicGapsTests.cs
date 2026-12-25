using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.PublicCheck;
using Aw.Sindri.Host.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.PublicCheck;

/// <summary>Ways a private text could still have left, or harmless text be stopped, each found by a review of the check.</summary>
[Collection(ProcessEnvironment.Name)]
public sealed class PublicGapsTests : IDisposable
{
    private readonly PublicCheckWorld _world = new();

    public PublicGapsTests() => _world.Publish("docs/words.md", "notes second first\n");

    public void Dispose() => _world.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task A_removed_line_of_a_diff_counts_and_a_context_line_does_not()
    {
        var context = Path.Combine(_world.Root, "context.diff");
        await File.WriteAllTextAsync(context, "--- a/notes\n+++ b/notes\n@@ -1,2 +1,2 @@\n quorble\n-first\n+second\n", TestContext.Current.CancellationToken);
        var changed = Path.Combine(_world.Root, "changed.diff");
        await File.WriteAllTextAsync(changed, "--- a/notes\n+++ b/notes\n@@ -1 +1 @@\n-quorble\n+second\n", TestContext.Current.CancellationToken);

        var (clean, said) = await _world.Run("public", "check", context, "--repo", _world.Clone);
        var (hit, found) = await _world.Run("public", "check", changed, "--repo", _world.Clone);

        Assert.True(clean == 0, said);
        Assert.True(hit == 1, found);
        Assert.Contains("changed.diff (removed line):4: rule 4", found, StringComparison.Ordinal);
        Assert.DoesNotContain("quorble", found, StringComparison.OrdinalIgnoreCase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unexpected_failure_of_the_check_is_exit_2()
    {
        await using var services = new ServiceCollection().AddSingleton<IService<CheckPublicTextRequest, CheckPublicTextResponse>>(new Broken()).BuildServiceProvider();
        using var said = new StringWriter();
        var verbs = new PublicVerbs(services, new Output(said, said, JsonSerializerOptions.Default));

        var exit = await verbs.Run(["check", "anything"], TestContext.Current.CancellationToken);

        Assert.Equal(2, exit);
        Assert.DoesNotContain("quorble", said.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_home_with_no_private_names_is_exit_2()
    {
        await File.WriteAllTextAsync(Path.Combine(_world.Home, "profile", "profile.yaml"), "schemaVersion: 1\nuser: dev-one\nrepos: []", TestContext.Current.CancellationToken);
        File.Delete(Path.Combine(_world.Home, "context", "context.db"));
        PublicCheckWorld.Write(_world.Root, "text.txt", "notes\n");

        var (exit, output) = await _world.Run("public", "check", Path.Combine(_world.Root, "text.txt"), "--repo", _world.Clone);

        Assert.True(exit == 2, output);
        Assert.Contains(_world.Home, output, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_output_says_which_home_gave_the_names_and_what_fills_an_empty_list()
    {
        PublicCheckWorld.Write(_world.Root, "text.txt", "notes\n");
        var (_, clean) = await _world.Run("public", "check", Path.Combine(_world.Root, "text.txt"), "--repo", _world.Clone);
        _world.Lookups("DELETE FROM linear_member");

        var (exit, empty) = await _world.Run("public", "check", Path.Combine(_world.Root, "text.txt"), "--repo", _world.Clone);

        Assert.Contains("names from " + _world.Home, clean, StringComparison.Ordinal);
        Assert.Equal(2, exit);
        Assert.Contains("linear_member", empty, StringComparison.Ordinal);
        Assert.Contains("sindri index sync linear", empty, StringComparison.Ordinal);
    }

    private sealed class Broken : IService<CheckPublicTextRequest, CheckPublicTextResponse>
    {
        public ValueTask<Result<CheckPublicTextResponse>> Handle(CheckPublicTextRequest request, CancellationToken cancellationToken) =>
            throw new TimeoutException("quorble");
    }
}

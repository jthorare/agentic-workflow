using System.Text.Json;
using Aw.Context.Core.Engine;
using Aw.Context.Infrastructure.Sources;

namespace Aw.Context.Tests.Library;

/// <summary>Where the library's 'aw' root defaults to (issue 4683): its own variable first, so a scratch run reads no doc of the box's real state folder.</summary>
[Trait("Lane", "unit")]
public sealed class LibraryHostFromEnvironmentTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] set) =>
        name => set.Where(s => string.Equals(s.Name, name, StringComparison.Ordinal)).Select(static s => s.Value).FirstOrDefault();

    [Fact]
    public void The_aw_root_defaults_to_the_state_folder()
    {
        var host = LibraryHostFromEnvironment.Read(Env(("HOME", "/home/o"), ("AW_STATE_DIR", "/srv/state")));

        Assert.Equal("/srv/state", host.StateDefault);
        Assert.Equal("/srv/state/sindri-app", host.SindriHome);
    }

    [Fact]
    public void The_library_variable_moves_the_aw_root_and_nothing_else()
    {
        var host = LibraryHostFromEnvironment.Read(Env(("HOME", "/home/o"), ("AW_STATE_DIR", "/srv/state"), ("AW_SINDRI_LIBRARY_STATE_DIR", "/tmp/run/library-state")));

        Assert.Equal("/tmp/run/library-state", host.StateDefault);
        Assert.Equal("/srv/state/sindri-app", host.SindriHome);
    }

    [Fact]
    public void An_empty_library_variable_is_ignored()
    {
        var host = LibraryHostFromEnvironment.Read(Env(("HOME", "/home/o"), ("AW_SINDRI_LIBRARY_STATE_DIR", string.Empty)));

        Assert.Equal("/home/o/.agentic-workflow", host.StateDefault);
    }

    [Fact]
    public void The_profile_state_folder_beats_the_library_variable()
    {
        var host = LibraryHostFromEnvironment.Read(Env(("HOME", "/home/o"), ("AW_STATE_DIR", "/srv/state"), ("AW_SINDRI_LIBRARY_STATE_DIR", "/tmp/run/library-state")));
        var settings = SettingsReader.Read(JsonDocument.Parse("""{"sources":{"library":{"stateDir":"/srv/profile-aw"}}}""").RootElement.Clone());

        var roots = LibraryPaths.Resolve(settings.Value.Library!, host).Value;

        Assert.Equal("/srv/profile-aw", roots.Single(r => r.IsAw).Path);
    }
}

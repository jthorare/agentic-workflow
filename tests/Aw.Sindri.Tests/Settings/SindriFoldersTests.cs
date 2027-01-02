using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Sandbox;

namespace Aw.Sindri.Tests.Settings;

/// <summary>Aw.Sindri.Launch and Aw.Sindri.Sandbox read Sindri's folders themselves, so both readers must name the same ones: a launch secret written in another home is never checked.</summary>
public sealed class SindriFoldersTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(null, null)]
    [InlineData("/state", null)]
    [InlineData(null, "/own/home")]
    [InlineData("/state", "/own/home")]
    [InlineData("", "")]
    [InlineData("state", "own/../home")]
    public void The_adapters_read_the_same_folders_as_the_settings(string? state, string? home)
    {
        string? Read(string name) => name switch { "AW_STATE_DIR" => state, "AW_SINDRI_HOME" => home, _ => null };

        var settings = SettingsFromEnvironment.Read(Read);
        var folders = SindriFolders.Read(Read);

        Assert.Equal((settings.Home, settings.StateDirectory, settings.EndpointPath), (folders.Home, folders.StateDirectory, folders.EndpointPath));
    }
}

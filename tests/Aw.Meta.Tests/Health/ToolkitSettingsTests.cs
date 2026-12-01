using Aw.Meta.Infrastructure;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Health;

// Issue #4578: the toolkit checkout is $AW_TOOLKIT, else ~/.agentic-workflow/toolkit, and only when that path is an existing directory.
// A path that isn't one is no toolkit (Toolkit is null), so the binary drift line says "no toolkit checkout" instead of a git error.
public sealed class ToolkitSettingsTests : IDisposable
{
    private readonly TempDirectory _state = new();

    public void Dispose() => _state.Dispose();

    [Fact, Trait("Lane", "unit")]
    public void A_toolkit_path_that_is_no_directory_is_no_toolkit()
    {
        var settings = SettingsFromEnvironment.Read(Environment(Path.Combine(_state.Path, "no-such-toolkit")));

        Assert.Null(settings.Paths.Toolkit);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_existing_toolkit_directory_is_the_toolkit()
    {
        var toolkit = Directory.CreateDirectory(Path.Combine(_state.Path, "toolkit")).FullName;

        var settings = SettingsFromEnvironment.Read(Environment(toolkit));

        Assert.Equal(toolkit, settings.Paths.Toolkit);
    }

    private Func<string, string?> Environment(string toolkit)
    {
        var map = new Dictionary<string, string?>(StringComparer.Ordinal) { ["AW_STATE_DIR"] = _state.Path, ["AW_TOOLKIT"] = toolkit };
        return name => map.GetValueOrDefault(name);
    }
}

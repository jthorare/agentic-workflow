using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Theme;

namespace Aw.Sindri.Ui.Tests.Architecture;

/// <summary>
/// A test that uses the headless session waits for the UI thread while the other UI tests have it, and the wait counts as its own time, so in the unit lane it goes over the lane's limit by chance
/// (#6961). This reads the test sources of this project, the one with a long queue for the
/// session, so a unit test here that names the session or a helper that dispatches on it fails.
/// </summary>
[Lane(TestLane.Unit)]
public sealed partial class UiSessionLaneTests
{
    [Fact]
    public void No_unit_test_uses_the_headless_session()
    {
        var tests = Path.Combine(UiSource.Root, "tests", "Aw.Sindri.Ui.Tests");
        var offenders = Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Where(static f => !f.EndsWith(nameof(UiSessionLaneTests) + ".cs", StringComparison.Ordinal))
            .Select(f => (Name: Path.GetRelativePath(UiSource.Root, f).Replace('\\', '/'), Text: File.ReadAllText(f)))
            .Where(static f => !f.Name.Contains("/obj/", StringComparison.Ordinal) && UnitLane.IsMatch(f.Text) && Session.IsMatch(f.Text))
            .Select(static f => f.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0, "These unit tests use the headless session: give them [Lane(TestLane.Integration)].\n" + string.Join('\n', offenders));
    }

    [GeneratedRegex("""Lane\(TestLane\.Unit\)|Trait\("Lane", ?"unit"\)""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnitLane { get; }

    [GeneratedRegex(@"\b(HeadlessUnitTestSession\.|AvaloniaFact\b|AvaloniaTheory\b|FrameHost\b)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Session { get; }
}

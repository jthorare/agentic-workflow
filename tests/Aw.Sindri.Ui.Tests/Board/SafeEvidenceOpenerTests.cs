using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>An agent's program can write the evidence file, so nothing that could run is ever opened.</summary>
[Lane(TestLane.Unit)]
public sealed class SafeEvidenceOpenerTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("evidence");
    private readonly FakeLauncher _system = new();
    private readonly List<IReadOnlyList<string>> _started = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Delete(recursive: true);

    private string Kept(string name)
    {
        var path = Path.Combine(_root.FullName, name);
        File.WriteAllText(path, "x");
        _system.AddFile(path);
        return path;
    }

    private LinkLaunch Launch() => new(new EditorLauncher(_system, static () => new EditorEnvironment(Configured: null, Visual: null, Editor: null), argv =>
    {
        _started.Add(argv);
        return true;
    }));

    [Theory]
    [InlineData("run.command")]
    [InlineData("run.sh")]
    [InlineData("App.app")]
    [InlineData("a.scpt")]
    [InlineData("a.workflow")]
    [InlineData("a.webloc")]
    [InlineData("a.html")]
    [InlineData("plain")]
    public async Task A_file_that_could_run_is_refused_in_words(string name)
    {
        var launch = Launch();

        Assert.False(await SafeEvidenceOpener.Open(launch, new ProofEvidenceView(name, _root.FullName, Kept(name)), Token));

        Assert.StartsWith("Not opened", launch.FailedText, StringComparison.Ordinal);
        Assert.Empty(_started);
        Assert.Empty(_system.Opened);
    }

    [Fact]
    public async Task A_picture_opens_and_a_text_file_is_only_shown_in_the_file_browser()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Finder is on macOS only");
        var (picture, text) = (Kept("after.png"), Kept("pack.json"));
        var launch = Launch();

        Assert.True(await SafeEvidenceOpener.Open(launch, new ProofEvidenceView("after.png", _root.FullName, picture), Token));
        Assert.True(await SafeEvidenceOpener.Open(launch, new ProofEvidenceView("pack.json", _root.FullName, text), Token));

        Assert.Equal([picture], _system.Opened, StringComparer.Ordinal);
        Assert.Equal(["/usr/bin/open", "-R", text], Assert.Single(_started), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_link_a_path_outside_the_folder_and_a_web_address_are_refused()
    {
        var target = Kept("real.png");
        var link = Path.Combine(_root.FullName, "link.png");
        _ = File.CreateSymbolicLink(link, target);
        string[] paths = [link, Path.Combine(_root.FullName, "..", _root.Name, "real.png"), "/etc/real.png", "https://example.com/real.png"];

        foreach (var path in paths)
        {
            var launch = Launch();
            Assert.False(await SafeEvidenceOpener.Open(launch, new ProofEvidenceView("x.png", _root.FullName, path), Token), path);
            Assert.True(launch.Failed);
        }

        Assert.Empty(_system.Opened);
    }

    [Fact]
    public async Task A_file_sindri_no_longer_keeps_says_so()
    {
        var launch = Launch();

        Assert.False(await SafeEvidenceOpener.Open(launch, new ProofEvidenceView("x.png", _root.FullName), Token));

        Assert.Equal("Artifact pruned", launch.FailedText);
    }
}

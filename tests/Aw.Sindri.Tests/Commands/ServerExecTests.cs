using Aw.Kernel.Testing;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Cli.Delegation;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>The hand-over from 'sindri' to 'sindri-server' beside it.</summary>
public sealed class ServerExecTests : IDisposable
{
    private readonly TempHome _bin = new();
    private (string Program, string[] Arguments)? _ran;

    private string Sindri => Path.Combine(_bin.Path, "sindri");

    private string Server => Path.Combine(RealPath.Of(_bin.Path)!, "sindri-server");   // why: TempHome made the folder

    public void Dispose() => _bin.Dispose();

    private ServerExec Exec(string? dotnetRoot = null) => new(Sindri, name => name == "DOTNET_ROOT" ? dotnetRoot : null, (program, arguments) =>
    {
        _ran = (program, arguments);
        return "Exec format error";
    });

    [Theory, Trait("Lane", "integration")]
    [InlineData("serve", "serve")]
    [InlineData("--headless", "--headless")]
    [InlineData("remote connect box", "--local remote connect box")]
    public void The_server_gets_the_same_words_and_a_local_verb_behind_its_flag(string line, string handed)
    {
        File.WriteAllText(Sindri, string.Empty);
        File.WriteAllText(Server, string.Empty);
        var args = line.Split(' ');

        var refused = Exec().Run(args, CliRoutes.Of(args));

        Assert.Equal((Server, handed), (_ran?.Program, string.Join(' ', _ran?.Arguments ?? [])));
        Assert.Equal("SND-CLI-004", refused.Code);   // exec came back, so it failed
        Assert.Contains("Exec format error", refused.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_missing_server_is_named_at_once_and_PATH_is_never_searched()
    {
        File.WriteAllText(Sindri, string.Empty);

        var refused = Exec().Run(["serve"], CliRoute.Daemon);

        Assert.Equal("SND-CLI-004", refused.Code);
        Assert.Contains("sindri-server isn't in " + RealPath.Of(_bin.Path), refused.Message, StringComparison.Ordinal);
        Assert.Null(_ran);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_linked_sindri_finds_the_server_beside_the_real_program()
    {
        File.WriteAllText(Sindri, string.Empty);
        File.WriteAllText(Server, string.Empty);
        using var elsewhere = new TempHome();
        var link = Path.Combine(elsewhere.Path, "sindri");
        _ = File.CreateSymbolicLink(link, Sindri);

        Assert.Equal(Server, ServerBinary.Find(link));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_framework_dependent_server_without_a_runtime_is_refused_before_it_starts()
    {
        File.WriteAllText(Sindri, string.Empty);
        File.WriteAllText(Server, string.Empty);
        File.WriteAllText(Server + ".runtimeconfig.json", "{}");

        var refused = Exec(dotnetRoot: _bin.Path).Run(["serve"], CliRoute.Daemon);

        Assert.Equal("SND-CLI-004", refused.Code);
        Assert.Contains("DOTNET_ROOT is " + _bin.Path, refused.Message, StringComparison.Ordinal);
        Assert.Null(_ran);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_program_that_cannot_be_run_says_why() =>
        Assert.NotEmpty(ProcessReplace.With(Path.Combine(_bin.Path, "nothing-here"), []));
}

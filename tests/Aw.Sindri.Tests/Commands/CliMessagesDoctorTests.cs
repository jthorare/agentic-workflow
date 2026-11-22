using Aw.Sindri.Host.Commands;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// 'sindri messages doctor' through the verb table exactly as Program runs it (messages spec §8.4, M1f): only the four messages:* rows, in process, with no
/// control plane running.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class CliMessagesDoctorTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;

    public CliMessagesDoctorTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
    }

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _home.Dispose();
        _out.Dispose();
        _error.Dispose();
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Messages_doctor_prints_only_the_four_messages_rows_without_a_control_plane()
    {
        var exit = await CommandTable.Run(["messages", "doctor"], name => name == "AW_SINDRI_HOME" ? _home.Path : null, TimeProvider.System);

        var names = _out.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]).ToArray();
        Assert.Equal(["messages:token", "messages:sync", "messages:store", "messages:model"], names, StringComparer.Ordinal);
        Assert.InRange(exit, 0, 1);   // no slack:messages connection: 'ok ... not configured', or a warn when a store can't be read in a bare home
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_unknown_messages_verb_answers_with_the_messages_usage_not_unknown_command()
    {
        var exit = await CommandTable.Run(["messages", "send"], name => name == "AW_SINDRI_HOME" ? _home.Path : null, TimeProvider.System);

        Assert.Equal(2, exit);
        Assert.DoesNotContain("SND-CLI-001", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("usage: sindri messages status|doctor|list|conversations|thread|show|search", _error.ToString(), StringComparison.Ordinal);
    }
}

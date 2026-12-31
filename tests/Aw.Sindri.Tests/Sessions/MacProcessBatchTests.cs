using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The macOS table asks one lsof about all processes, and gives each its own part of the answer.</summary>
[Lane(TestLane.Unit)]
public sealed class MacProcessBatchTests
{
    private static MacProcessTable Table(Lsof lsof) => new(lsof, new PlantedMacArguments(), ownUid: 501, new FakeTimeProvider(KnownInstants.Epoch));

    [Fact]
    public void One_lsof_gives_the_open_files_of_every_process()
    {
        var lsof = new Lsof("p100\nf3\ntREG\nd0x1\nn/h/pages/a.jsonl\nf4\ntunix\nd0xabc\nn/tmp/x.sock\np200\nf3\ntREG\nd0x1\nn/h/b.jsonl\n");

        var files = Table(lsof).OpenFiles([100, 200, 300], CancellationToken.None)!;

        Assert.Equal("/usr/sbin/lsof -nP -a -p 100,200,300 -d 0-65535 -F pftdn", Assert.Single(lsof.Calls));
        Assert.Equal(["/h/pages/a.jsonl", MacLsof.SocketLink(0xabc)], files[100]);
        Assert.Equal(["/h/b.jsonl"], files[200]);
        Assert.False(files.ContainsKey(300));   // it ended
    }

    [Fact]
    public void One_lsof_gives_the_directory_of_every_process()
    {
        var lsof = new Lsof("p100\nfcwd\nn/w/a\np200\nfcwd\nn/w/b\np300\n");

        var directories = Table(lsof).Cwds([100, 200, 300], CancellationToken.None)!;

        Assert.Equal("/usr/sbin/lsof -nP -a -p 100,200,300 -d cwd -F pftdn", Assert.Single(lsof.Calls));
        Assert.Equal([(100, "/w/a"), (200, "/w/b")], directories.Select(static d => (d.Key, d.Value)).Order());
    }

    [Fact]
    public void An_lsof_without_an_answer_is_told_from_one_that_found_nothing()
    {
        Assert.Null(Table(new Lsof(output: null)).OpenFiles([100], CancellationToken.None));
        Assert.Null(Table(new Lsof(output: null)).Cwds([100], CancellationToken.None));
        Assert.Empty(Table(new Lsof(string.Empty)).OpenFiles([100], CancellationToken.None)!);
    }

    private sealed class Lsof(string? output) : IMacTools
    {
        public List<string> Calls { get; } = [];

        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Calls.Add(tool + " " + string.Join(' ', arguments));
            return output;
        }
    }
}

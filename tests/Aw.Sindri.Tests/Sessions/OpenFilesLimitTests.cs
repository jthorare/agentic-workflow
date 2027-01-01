using System.Globalization;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>A busy process has hundreds of files open, and its socket can be the last one: both process tables still give it.</summary>
public sealed class OpenFilesLimitTests
{
    private const int Files = 300;

    [Fact, Trait("Lane", "unit")]
    public void The_macOS_table_finds_a_socket_opened_after_300_files()
    {
        var files = new MacProcessTable(new ManyFiles(), new PlantedMacArguments(), ownUid: 501, TimeProvider.System).OpenFiles(100);

        Assert.Contains(MacLsof.SocketLink(0xabc), files, StringComparer.Ordinal);
        Assert.Equal(Files + 1, files.Count);
    }

    [Fact, Trait("Lane", "integration")]
    public void The_proc_table_gives_all_of_301_open_files()
    {
        var root = Directory.CreateTempSubdirectory("aw-proc-fd").FullName;
        try
        {
            var descriptors = Directory.CreateDirectory(Path.Combine(root, "100", "fd")).FullName;
            for (var i = 0; i < Files; i++)
            {
                _ = File.CreateSymbolicLink(Path.Combine(descriptors, i.ToString(CultureInfo.InvariantCulture)), "/nonexistent-fixture-root/open-file");
            }

            _ = File.CreateSymbolicLink(Path.Combine(descriptors, Files.ToString(CultureInfo.InvariantCulture)), "socket:[2748]");

            var files = new ProcProcessTable(root, SessionFixtures.OwnUid, new FakeTimeProvider(KnownInstants.Epoch)).OpenFiles(100);

            Assert.Contains("socket:[2748]", files, StringComparer.Ordinal);
            Assert.Equal(Files + 1, files.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>lsof answering with 300 files and then one unix socket.</summary>
    private sealed class ManyFiles : IMacTools
    {
        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            var output = new StringBuilder("p100\n");
            for (var i = 0; i < Files; i++)
            {
                _ = output.Append(CultureInfo.InvariantCulture, $"f{i}\ntREG\nd0x1\nn/nonexistent-fixture-root/file-{i}\n");
            }

            return output.Append(CultureInfo.InvariantCulture, $"f{Files}\ntunix\nd0xabc\nn/nonexistent-fixture-root/x.sock\n").ToString();
        }
    }
}

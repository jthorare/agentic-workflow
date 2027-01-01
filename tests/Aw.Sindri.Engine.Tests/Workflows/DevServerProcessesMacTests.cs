using System.Buffers.Binary;
using System.Text;
using Aw.Sindri.Infrastructure.Workflows.DevServer;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Tests the macOS KERN_PROCARGS2 command-line parser used by <see cref="DevServerProcesses"/> when setuid /bin/ps cannot run inside Seatbelt.</summary>
public sealed class DevServerProcessesMacTests
{
    [Fact, Trait("Lane", "unit")]
    public void ParseMacArgumentsLine_reconstructs_temporal_start_dev_command_for_parse()
    {
        const string Db = "/private/tmp/aw-test/temporal.db";
        string[] argv = ["/state/cache/bin/temporal-1.9.1/temporal", "server", "start-dev", "--port", "41234", "--ui-port", "41235", "--db-filename", Db];
        var block = BuildProcArgs2(argv[0], argv, ["HOME=/tmp/home", "PATH=/usr/bin"]);

        var line = DevServerProcesses.ParseMacArgumentsLine(4242, block);

        Assert.NotNull(line);
        var server = DevServerProcesses.Parse(line, Db);
        Assert.NotNull(server);
        Assert.Equal(4242, server.ProcessId);
        Assert.Equal(41234, server.Frontend.Port);
        Assert.Equal(41235, server.UiPort);
        Assert.Equal(argv[0], server.Executable);
    }

    [Fact, Trait("Lane", "unit")]
    public void ParseMacArgumentsLine_rejects_invalid_or_empty_blocks()
    {
        Assert.Null(DevServerProcesses.ParseMacArgumentsLine(0, BuildProcArgs2("/bin/x", ["/bin/x"], [])));
        Assert.Null(DevServerProcesses.ParseMacArgumentsLine(10, []));
        Assert.Null(DevServerProcesses.ParseMacArgumentsLine(10, new byte[4]));
        Assert.Null(DevServerProcesses.ParseMacArgumentsLine(10, BuildProcArgs2("/bin/x", [], [])));
    }

    private static byte[] BuildProcArgs2(string execPath, string[] argv, string[] env)
    {
        using var stream = new MemoryStream();
        Span<byte> argc = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(argc, argv.Length);
        stream.Write(argc);
        stream.Write(Encoding.UTF8.GetBytes(execPath));
        stream.Write([0, 0, 0]);
        foreach (var arg in argv)
        {
            stream.Write(Encoding.UTF8.GetBytes(arg));
            stream.WriteByte(0);
        }

        foreach (var entry in env)
        {
            stream.Write(Encoding.UTF8.GetBytes(entry));
            stream.WriteByte(0);
        }

        return stream.ToArray();
    }
}

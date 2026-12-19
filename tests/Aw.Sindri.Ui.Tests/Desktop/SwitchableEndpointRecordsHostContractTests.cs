using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The switchable endpoint record bound to the same contract with a host picked: it is remote/hosts/&lt;host&gt;/control.json.</summary>
[Lane(TestLane.Integration)]
public sealed class SwitchableEndpointRecordsHostContractTests : EndpointRecordSourceContract, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string HostFile => Path.Combine(_dir, "remote", "hosts", "box", "control.json");

    private SwitchableEndpointRecords Source()
    {
        var selection = new CurrentHostSelection();
        selection.Set("box");
        return new SwitchableEndpointRecords(new FileEndpointRecords(Path.Combine(_dir, "control.json")), new RemoteHostFiles(_dir), selection);
    }

    protected override IEndpointRecordSource With(byte[]? record)
    {
        if (record is not null)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(HostFile)!); // why: HostFile always has a directory
            File.WriteAllBytes(HostFile, record);
        }

        return Source();
    }

    protected override IEndpointRecordSource? Unreadable(EndpointRecordFailure why)
    {
        if (why != EndpointRecordFailure.NotAFile)
        {
            return null;
        }

        _ = Directory.CreateDirectory(HostFile);
        return Source();
    }
}

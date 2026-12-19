using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The switchable endpoint record bound to the endpoint record contract: with no host picked it is this computer's control.json.</summary>
[Lane(TestLane.Integration)]
public sealed class SwitchableEndpointRecordsLocalContractTests : EndpointRecordSourceContract, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    protected override IEndpointRecordSource With(byte[]? record)
    {
        var path = Path.Combine(_dir, "home", "control.json");
        if (record is not null)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!); // why: Combine above always has a directory
            File.WriteAllBytes(path, record);
        }

        return new SwitchableEndpointRecords(new FileEndpointRecords(path), new RemoteHostFiles(Path.Combine(_dir, "home")), new CurrentHostSelection());
    }

    protected override IEndpointRecordSource? Unreadable(EndpointRecordFailure why)
    {
        if (why != EndpointRecordFailure.NotAFile)
        {
            return null;   // the file-mode cases are bound by the file adapter's own contract test
        }

        var path = Path.Combine(_dir, "home", "control.json");
        _ = Directory.CreateDirectory(path);
        return new SwitchableEndpointRecords(new FileEndpointRecords(path), new RemoteHostFiles(Path.Combine(_dir, "home")), new CurrentHostSelection());
    }
}

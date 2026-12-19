using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// The endpoint record of the host the app talks to: this computer's control.json while no host is picked, else that host's
/// remote/hosts/&lt;host&gt;/control.json, which 'sindri remote connect' writes while its tunnel is up. The control plane follower re-reads it every
/// 2 s, so a switch moves the whole app (API calls, event stream, terminals) with no other change.
/// </summary>
/// <param name="local">This computer's record.</param>
/// <param name="files">The remote hosts' files.</param>
/// <param name="selection">Which host the app talks to.</param>
internal sealed class SwitchableEndpointRecords(IEndpointRecordSource local, RemoteHostFiles files, CurrentHostSelection selection) : IEndpointRecordSource
{
    public string Location => HostPath() ?? local.Location;

    public ValueTask<EndpointRecordRead> Read(CancellationToken cancellationToken)
    {
        if (selection.Host is null)
        {
            return local.Read(cancellationToken);
        }

        // A stored name that can't be a host reads as no record, never as this computer's (that would show the wrong Sindri).
        return HostPath() is { } path ? new FileEndpointRecords(path).Read(cancellationToken) : ValueTask.FromResult(EndpointRecordRead.None);
    }

    private string? HostPath() => selection.Host is { } host ? files.Control(host) : null;
}

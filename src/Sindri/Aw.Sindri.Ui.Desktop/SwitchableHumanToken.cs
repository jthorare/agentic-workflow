using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// The credential for the host the app talks to: this computer's human token while no host is picked, else that host's device.token (one line),
/// read at each call like the local one. No token for a host reads as null, never as this computer's token.
/// </summary>
/// <param name="local">This computer's token.</param>
/// <param name="files">The remote hosts' files.</param>
/// <param name="selection">Which host the app talks to.</param>
internal sealed class SwitchableHumanToken(IHumanTokenSource local, RemoteHostFiles files, CurrentHostSelection selection) : IHumanTokenSource
{
    public string Location => HostPath() ?? local.Location;

    public ValueTask<string?> Read(CancellationToken cancellationToken)
    {
        if (selection.Host is null)
        {
            return local.Read(cancellationToken);
        }

        return HostPath() is { } path ? new FileHumanToken(path).Read(cancellationToken) : ValueTask.FromResult<string?>(null);
    }

    private string? HostPath() => selection.Host is { } host ? files.Token(host) : null;
}

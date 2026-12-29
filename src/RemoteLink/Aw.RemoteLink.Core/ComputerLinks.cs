using System.Collections.Concurrent;
using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The links of this phone, one per computer. The app makes one of these; the calls of the Features slices reach a link through it. Disposing it ends every link.</summary>
public sealed class ComputerLinks(LinkPorts ports, LinkEnvironment environment) : IAsyncDisposable
{
    private readonly ConcurrentDictionary<ComputerId, ComputerLink> _links = new();
    private volatile bool _away;

    /// <summary>The app leaves the screen: every link is told, and so is one made before <see cref="Resume"/>.</summary>
    public void Suspend()
    {
        _away = true;
        foreach (var link in _links.Values)
        {
            _ = link.Suspend();
        }
    }

    /// <summary>
    /// The app is back on the screen: every link is told. Only one of them is dialled when it is at rest, as <see cref="ComputerLink.Resume"/> does; the others
    /// are only probed when they are up.
    /// </summary>
    /// <param name="dial">The computer to dial, or null for none.</param>
    public void Resume(ComputerId? dial)
    {
        _away = false;
        foreach (var link in _links.Values)
        {
            _ = link.Computer.Id == dial ? link.Resume() : link.OnScreen();
        }
    }

    /// <summary>Disconnects every link, as <see cref="ComputerLink.Disconnect"/> does.</summary>
    /// <returns>Completes when nothing is left open.</returns>
    public Task DisconnectAll() => Task.WhenAll(_links.Values.Select(static link => link.Disconnect().AsTask()));

    /// <summary>Gets the link of a computer, making it on first use. A computer with a new host, user or port gets a new link when the old one is idle or failed; a new name alone keeps the link.</summary>
    /// <param name="computer">What the person typed.</param>
    /// <returns>The link, or the refusal for input that fails validation or a computer whose link is still busy.</returns>
    public Result<ComputerLink> For(Computer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        var checkedComputer = computer.Check();
        if (checkedComputer.IsError)
        {
            return checkedComputer.Error;
        }

        var link = _links.GetOrAdd(computer.Id, static (_, args) => new ComputerLink(args.Computer, args.Ports, args.Environment), (Computer: computer, Ports: ports, Environment: environment));
        if (link.Computer with { Name = computer.Name } == computer)   // the link never reads the name
        {
            return Told(link);
        }

        if (link.State.Phase is not (LinkPhase.Idle or LinkPhase.Failed))
        {
            return RemoteLinkErrors.Busy.With("this computer's link is in use; disconnect before changing the computer");
        }

        var fresh = new ComputerLink(computer, ports, environment);
        _links[computer.Id] = fresh;
        _ = link.Disconnect().AsTask();   // the replaced link is idle or failed: a dial it still has in mind would go to the old address
        return Told(fresh);
    }

    // A link made while the app is away starts off the screen too.
    private ComputerLink Told(ComputerLink link)
    {
        if (_away)
        {
            _ = link.Suspend();
        }

        return link;
    }

    /// <summary>Finds the link of a computer.</summary>
    /// <param name="computer">The computer's id.</param>
    /// <returns>The link, or null when none was made.</returns>
    public ComputerLink? Find(ComputerId computer) => _links.TryGetValue(computer, out var link) ? link : null;

    /// <summary>Makes one call on a computer's link.</summary>
    /// <param name="computer">The computer's id.</param>
    /// <param name="call">The call.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>What the call returned, or the refusal when no link exists.</returns>
    public ValueTask<Result<LinkState>> Do(ComputerId computer, Func<ComputerLink, CancellationToken, ValueTask<Result<LinkState>>> call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);
        return Find(computer) is { } link
            ? call(link, cancellationToken)
            : ValueTask.FromResult<Result<LinkState>>(RemoteLinkErrors.UnknownComputer.With($"no link exists for computer {computer}; connect first"));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var link in _links.Values)
        {
            await link.DisposeAsync().ConfigureAwait(false);
        }
    }
}

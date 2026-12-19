using Aw.Kernel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The in-memory remote hosts port: the hosts a test seeded, what Connect and Disconnect were asked, and keeper lines a test emits.</summary>
internal sealed class FakeRemoteHosts : IRemoteHosts
{
    /// <summary>The hosts <see cref="List"/> answers.</summary>
    public List<RemoteHostRow> Hosts { get; } = [];

    /// <summary>The ssh config names <see cref="List"/> offers.</summary>
    public List<string> Suggestions { get; } = [];

    /// <summary>Every host Connect was asked for, in order.</summary>
    public List<string> Connects { get; } = [];

    /// <summary>Every Disconnect asked: the host and whether it forgot.</summary>
    public List<(string Host, bool Forget)> Disconnects { get; } = [];

    /// <summary>When set, <see cref="List"/> fails with it.</summary>
    public Error? ListFailure { get; set; }

    /// <summary>When set, Connect fails with it.</summary>
    public Error? ConnectFailure { get; set; }

    /// <summary>When set, Disconnect fails with it.</summary>
    public Error? DisconnectFailure { get; set; }

    /// <summary>The state Connect answers with.</summary>
    public RemoteHostPhase ConnectPhase { get; set; } = RemoteHostPhase.Connected;

    /// <summary>The reason Connect answers with.</summary>
    public string? ConnectReason { get; set; }

    /// <summary>The code Connect answers with.</summary>
    public string? ConnectCode { get; set; }

    /// <summary>When set, Connect waits for it, so a test sees the row while it is connecting.</summary>
    public TaskCompletionSource? ConnectGate { get; set; }

    public event EventHandler<RemoteHostChangedEventArgs>? Changed;

    /// <summary>A keeper line: raises <see cref="Changed"/>.</summary>
    /// <param name="row">The row the keeper reported.</param>
    public void Emit(RemoteHostRow row) => Changed?.Invoke(this, new RemoteHostChangedEventArgs(row));

    public ValueTask<Result<RemoteHostList>> List(CancellationToken cancellationToken) =>
        ValueTask.FromResult(ListFailure is { } failure ? Results.Failure<RemoteHostList>(failure) : Results.Success(new RemoteHostList([.. Hosts], [.. Suggestions])));

    public async ValueTask<Result<RemoteHostRow>> Connect(string host, CancellationToken cancellationToken)
    {
        Connects.Add(host);
        if (ConnectGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return ConnectFailure is { } failure
            ? Results.Failure<RemoteHostRow>(failure)
            : Results.Success(new RemoteHostRow(host, ConnectPhase, target: "me@10.0.0.2", localPort: ConnectPhase == RemoteHostPhase.Connected ? 50001 : null, paired: ConnectPhase == RemoteHostPhase.Connected, code: ConnectCode, reason: ConnectReason));
    }

    public ValueTask<Result<Unit>> Disconnect(string host, bool forget, CancellationToken cancellationToken)
    {
        Disconnects.Add((host, forget));
        return ValueTask.FromResult(DisconnectFailure is { } failure ? Results.Failure<Unit>(failure) : Results.Success(Unit.Value));
    }
}

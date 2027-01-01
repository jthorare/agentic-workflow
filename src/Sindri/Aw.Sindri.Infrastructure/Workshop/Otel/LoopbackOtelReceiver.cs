using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Loopback-only authenticated OTLP/HTTP JSON receiver on '127.0.0.1:&lt;port&gt;'.</summary>
internal sealed class LoopbackOtelReceiver : IWorkshopOtelReceiver
{
    private readonly int _capacity;

    internal LoopbackOtelReceiver(int capacity = WorkshopSpanRingBuffer.DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _capacity = capacity;
    }

    public ValueTask<Result<WorkshopOtelHandle>> Start(CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled<Result<WorkshopOtelHandle>>(cancellationToken)
            : ValueTask.FromResult(StartCore());

    private Result<WorkshopOtelHandle> StartCore()
    {
#pragma warning disable CA2000 // listener ownership transfers to LoopbackOtelSession (and is disposed on error below)
        var listener = new TcpListener(IPAddress.Loopback, 0);
#pragma warning restore CA2000
        try
        {
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
#pragma warning disable CA2000 // session ownership transfers to WorkshopOtelHandle.DisposeAsync
            var session = new LoopbackOtelSession(listener, port, token, _capacity);
#pragma warning restore CA2000
            return new WorkshopOtelHandle(port, token, session.Correlator, session.DisposeAsync);
        }
        catch (SocketException e)
        {
            listener.Dispose();
            return SindriErrors.WorkshopNotStarted.With("the local OTLP receiver could not bind 127.0.0.1: " + e.Message);
        }
    }
}

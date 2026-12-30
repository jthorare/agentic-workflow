using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>A program that is not part of a run and answers requests on a loopback port.</summary>
internal sealed class AnsweringProgram : IDisposable
{
    private readonly TcpListener _listener;
    private int _answered;

    internal AnsweringProgram(int port, int status = 200)
    {
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        Origin = WorkshopAnswers.Address(IPAddress.Loopback, ((IPEndPoint)_listener.LocalEndpoint).Port, "/");
        _ = Task.Run(() => Answer(status, TestContext.Current.CancellationToken), CancellationToken.None);
    }

    internal Uri Origin { get; }

    /// <summary>Gets how many requests it answered.</summary>
    internal int Answered => Volatile.Read(ref _answered);

    public void Dispose() => _listener.Dispose();

    private async Task Answer(int status, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                var stream = client.GetStream();
                _ = await stream.ReadAsync(new byte[4096], cancellationToken);
                _ = Interlocked.Increment(ref _answered);
                var reply = string.Create(CultureInfo.InvariantCulture, $"HTTP/1.1 {status} Reply\r\nLocation: /next\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(Encoding.ASCII.GetBytes(reply), cancellationToken);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // the test is over
        }
    }
}

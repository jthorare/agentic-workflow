using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>A program that is not part of a run and answers every request on a port with 200.</summary>
internal sealed class AnsweringProgram : IDisposable
{
    private readonly TcpListener _listener;
    private int _answered;

    internal AnsweringProgram(int port)
    {
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        _ = Task.Run(() => Answer(TestContext.Current.CancellationToken), CancellationToken.None);
    }

    /// <summary>Gets how many requests it answered.</summary>
    internal int Answered => Volatile.Read(ref _answered);

    public void Dispose() => _listener.Dispose();

    private async Task Answer(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                var stream = client.GetStream();
                _ = await stream.ReadAsync(new byte[4096], cancellationToken);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), cancellationToken);
                _ = Interlocked.Increment(ref _answered);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // the test is over
        }
    }
}

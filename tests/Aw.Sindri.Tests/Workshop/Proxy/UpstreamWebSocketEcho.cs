using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Tests.Workshop.Proxy;

internal static class UpstreamWebSocketEcho
{
    internal static async Task HandleAsync(NetworkStream stream, UpstreamObservedRequest request, CancellationToken ct)
    {
        var key = request.Headers.GetValueOrDefault("Sec-WebSocket-Key") ?? string.Empty;
        var accept = ComputeAccept(key);
        var handshake = $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(handshake), ct);
        await stream.FlushAsync(ct);
        await PumpAsync(stream, ct);
    }

    private static async Task PumpAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = new byte[2];
        while (!ct.IsCancellationRequested && await ReadExact(stream, header, ct))
        {
            var opcode = header[0] & 0x0F;
            var payload = await ReadPayload(stream, (header[1] & 0x80) != 0, header[1] & 0x7F, ct);
            if (payload is null || !await ReplyFrame(stream, opcode, payload, ct))
            {
                break;
            }
        }
    }

    private static async Task<byte[]?> ReadPayload(NetworkStream stream, bool masked, int len, CancellationToken ct)
    {
        var mask = masked ? new byte[4] : [];
        if (masked && !await ReadExact(stream, mask, ct))
        {
            return null;
        }

        var payload = new byte[len];
        if (len > 0 && !await ReadExact(stream, payload, ct))
        {
            return null;
        }

        if (masked)
        {
            for (var i = 0; i < payload.Length; i++)
            {
                payload[i] ^= mask[i % 4];
            }
        }

        return payload;
    }

    private static async Task<bool> ReplyFrame(NetworkStream stream, int opcode, byte[] payload, CancellationToken ct)
    {
        if (opcode == 0x8)
        {
            await stream.WriteAsync(new byte[] { 0x88, 0x00 }, ct);
            await stream.FlushAsync(ct);
            return false;
        }

        if (opcode == 0x1)
        {
            var reply = Encoding.UTF8.GetBytes("echo:" + Encoding.UTF8.GetString(payload));
            await stream.WriteAsync(new byte[] { 0x81, (byte)reply.Length }, ct);
            await stream.WriteAsync(reply, ct);
            await stream.FlushAsync(ct);
        }

        return true;
    }

    private static string ComputeAccept(string key)
    {
#pragma warning disable CA5350 // RFC 6455 mandates SHA-1 for Sec-WebSocket-Accept in WebSocket server handshakes.
        var hash = SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"));
#pragma warning restore CA5350
        return Convert.ToBase64String(hash);
    }

    private static async Task<bool> ReadExact(NetworkStream stream, byte[] target, CancellationToken ct)
    {
        var offset = 0;
        while (offset < target.Length)
        {
            var read = await stream.ReadAsync(target.AsMemory(offset, target.Length - offset), ct);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }
}

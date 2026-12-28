using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>
/// The signed note (ES256) Apple asks for in 'authorization'. Apple refuses one older than 60 minutes, and also a new one made less than
/// 20 minutes after the last, so one is used for 50 minutes.
/// </summary>
/// <param name="clock">Says how old the signed note is.</param>
internal sealed class ApplePushSigner(TimeProvider clock)
{
    private static readonly TimeSpan _useFor = TimeSpan.FromMinutes(50);

    private static readonly TimeSpan _notBefore = TimeSpan.FromMinutes(20);

    private readonly Lock _gate = new();

    private (ApplePushKey Key, string Signed, DateTimeOffset At)? _last;

    internal string For(ApplePushKey key)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (_last is { } last && last.Key == key && Younger(now - last.At, _useFor))
            {
                return last.Signed;
            }

            var signed = Sign(key, now);
            _last = (key, signed, now);
            return signed;
        }
    }

    /// <summary>Drops the signed note Apple called expired, unless it is too new to make another.</summary>
    /// <param name="refused">The one Apple refused.</param>
    /// <returns>True when the next send carries another one.</returns>
    internal bool Renew(string refused)
    {
        lock (_gate)
        {
            if (_last is not { } last || !string.Equals(last.Signed, refused, StringComparison.Ordinal))
            {
                return true;
            }

            if (Younger(clock.GetUtcNow() - last.At, _notBefore))
            {
                return false;
            }

            _last = null;
            return true;
        }
    }

    // why: a negative age means the clock was set back, so how old the signed note is isn't known
    private static bool Younger(TimeSpan age, TimeSpan than) => age >= TimeSpan.Zero && age < than;

    private static string Sign(ApplePushKey key, DateTimeOffset now)
    {
        var head = Part(json =>
        {
            json.WriteString("alg", "ES256");
            json.WriteString("kid", key.KeyId);
        });
        var claims = Part(json =>
        {
            json.WriteString("iss", key.TeamId);
            json.WriteNumber("iat", now.ToUnixTimeSeconds());
        });
        using var signer = ECDsa.Create();
        signer.ImportFromPem(key.Pem);
        var signature = signer.SignData(Encoding.ASCII.GetBytes(head + "." + claims), HashAlgorithmName.SHA256);
        return head + "." + claims + "." + Base64Url.EncodeToString(signature);
    }

    private static string Part(Action<Utf8JsonWriter> members)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            members(json);
            json.WriteEndObject();
        }

        return Base64Url.EncodeToString(buffer.WrittenSpan);
    }
}

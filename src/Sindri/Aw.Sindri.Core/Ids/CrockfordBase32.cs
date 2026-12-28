namespace Aw.Sindri.Core.Ids;

internal static class CrockfordBase32
{
    private const int Digits = 26;

    internal static string Encode(Guid id, bool uppercase)
    {
        var alphabet = uppercase ? "0123456789ABCDEFGHJKMNPQRSTVWXYZ" : "0123456789abcdefghjkmnpqrstvwxyz";
        var bytes = id.ToByteArray(bigEndian: true);
        var value = UInt128.Zero;
        foreach (var b in bytes)
        {
            value = (value << 8) | b;
        }

        var text = new char[Digits];
        for (var i = Digits - 1; i >= 0; i--)
        {
            text[i] = alphabet[(int)(value & 31)];
            value >>= 5;
        }

        return new string(text);
    }
}

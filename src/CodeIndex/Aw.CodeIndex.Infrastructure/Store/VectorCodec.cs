using SharedVectorCodec = Aw.Embeddings.VectorCodec;

namespace Aw.CodeIndex.Infrastructure.Store;

/// <summary>Embedding vectors as little-endian float32 blobs, delegating wire encoding and decoding to <see cref="SharedVectorCodec"/>.</summary>
internal static class VectorCodec
{
    internal static byte[] Encode(ReadOnlySpan<float> vector) => SharedVectorCodec.Encode(vector);

    internal static float[] Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return [];
        }

        if (bytes.Length % sizeof(float) != 0)
        {
            throw new InvalidDataException("a stored vector is not a whole number of floats");
        }

        var decoded = SharedVectorCodec.Decode(bytes, bytes.Length / sizeof(float));
        return decoded.IsSuccess
            ? decoded.Value
            : throw new InvalidDataException("a stored vector is not a whole number of floats");
    }

    internal static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            dot += (double)a[i] * b[i];
            na += (double)a[i] * a[i];
            nb += (double)b[i] * b[i];
        }

        return na == 0 || nb == 0 ? 0 : dot / Math.Sqrt(na * nb);
    }
}

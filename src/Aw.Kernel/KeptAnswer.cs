namespace Aw.Kernel;

/// <summary>An answer of an HTTP API, kept with the ETag that asks whether it still holds.</summary>
/// <typeparam name="T">What the caller made of the answer.</typeparam>
/// <param name="Tag">The answer's ETag, as the server wrote it.</param>
/// <param name="Value">The answer.</param>
/// <param name="Bytes">About how much memory it takes.</param>
public sealed record KeptAnswer<T>(string Tag, T Value, long Bytes)
    where T : notnull;

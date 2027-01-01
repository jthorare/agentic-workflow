using System.Text.Json;
using Aw.Kernel;

namespace Aw.Hooks.Core.Ports;

/// <summary>
/// Depth-bounded ('MaxDepth = 128') JSON parser and source-generated writer backed by 'HooksJsonContext'.
/// </summary>
public interface IHookJsonEngine
{
    /// <summary>Maximum allowed JSON nesting depth.</summary>
    public const int MaxJsonDepth = 128;

    /// <summary>Parses a raw JSON string into a <see cref="JsonDocument"/> enforcing <see cref="MaxJsonDepth"/>.</summary>
    /// <param name="json">Raw JSON text.</param>
    /// <returns>The parsed document (caller disposes), or an 'AW-HOOK-004' error.</returns>
    public Result<JsonDocument> ParseObject(string json);

    /// <summary>Attempts to parse <paramref name="text"/> as any JSON value enforcing <see cref="MaxJsonDepth"/>.</summary>
    /// <param name="text">Candidate JSON text.</param>
    /// <returns>The parsed document when valid, else null.</returns>
    public JsonDocument? TryParseAny(string text);
}

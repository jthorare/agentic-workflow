using System.Text.Json.Serialization;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Source-generated JSON context for 'Aw.Hooks' (NativeAOT-safe, zero reflection).
/// Depth-bounded parsing ('MaxDepth = 128') is enforced in <see cref="HookJsonEngine"/>.
/// </summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(FailOpenLogLine))]
[JsonSerializable(typeof(HookCostLogLine))]
internal sealed partial class HooksJsonContext : JsonSerializerContext;

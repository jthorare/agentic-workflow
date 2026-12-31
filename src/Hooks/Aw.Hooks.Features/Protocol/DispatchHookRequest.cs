using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol;

/// <summary>Request to decode, run enabled built-in handlers, and encode a provider hook event.</summary>
/// <param name="RawStdin">Raw JSON payload read from standard input.</param>
/// <param name="Options">Parsed execution options.</param>
public sealed record DispatchHookRequest(string RawStdin, HookExecutionOptions Options);

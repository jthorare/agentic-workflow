using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Whether the caller is proven to run outside a sandbox: a person, or a session that sent this start's token, which only a reader of Sindri's home has and no
/// sandbox can read. A sandboxed session can leave every launch header off, so headers can't decide.
/// </summary>
internal static class UnsandboxedCaller
{
    internal static bool Proven(ICallerContextAccessor callers) =>
        callers.Current is { Class: CallerClass.Human } or { HoldsHomeToken: true };
}

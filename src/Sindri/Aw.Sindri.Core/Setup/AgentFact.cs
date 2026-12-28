namespace Aw.Sindri.Core.Setup;

/// <summary>Which agent the workflows run on (first-run spec §3.1, step 5).</summary>
/// <param name="Target">The name of the first agent of the agreed order that can start here, or null while none can.</param>
public sealed record AgentFact(string? Target);

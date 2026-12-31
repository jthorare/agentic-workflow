namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Promote the held draft.</summary>
/// <param name="Reason">Why it goes ahead.</param>
/// <param name="StaleRepos">The repos the gate was waiting on that are not built at this moment (ordinal order); empty for <c>MapPublishReason.IndexReady</c> and <c>MapPublishReason.NoIndex</c>.</param>
public sealed record MapPublish(MapPublishReason Reason, IReadOnlyList<string> StaleRepos) : MapPublishAction;

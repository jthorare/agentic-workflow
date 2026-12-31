namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Outcome on the HTTP API.</summary>
public readonly record struct Outcome(MapPublish? Publish, MapHoldState Hold, DateTimeOffset Now);

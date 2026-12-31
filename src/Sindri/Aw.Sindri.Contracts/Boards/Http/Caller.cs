using Aw.Sindri.Contracts.Sessions.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Caller on the HTTP API.</summary>
public sealed record Caller(string Launch, IReadOnlyList<LaunchRow> Launches);

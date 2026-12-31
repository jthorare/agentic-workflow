using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Or on the HTTP API.</summary>
public sealed record Or(Node Left, Node Right) : Node;

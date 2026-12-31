using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>And on the HTTP API.</summary>
public sealed record And(Node Left, Node Right) : Node;

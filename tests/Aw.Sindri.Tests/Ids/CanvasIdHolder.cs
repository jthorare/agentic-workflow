using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Ids;

/// <summary>Wraps a CanvasId so the JSON tests can send a missing or null property.</summary>
public sealed record CanvasIdHolder(CanvasId Id);

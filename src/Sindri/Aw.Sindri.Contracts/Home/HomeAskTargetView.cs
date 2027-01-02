namespace Aw.Sindri.Contracts.Home;

/// <summary>Where an answer goes.</summary>
public sealed record HomeAskTargetView(
    string Source,
    string Ref,
    string? Run = null,
    string? Workflow = null,
    string? Node = null,
    int? LoopItem = null,
    string? WorkItem = null,
    string? Branch = null,
    string? Card = null,
    string? CardTitle = null);

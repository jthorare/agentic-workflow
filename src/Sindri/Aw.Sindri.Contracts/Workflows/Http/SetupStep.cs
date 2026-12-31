using Aw.Sindri.Contracts.Setup.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One step of the setup list, as GET /sindri/setup answers it. Every text is plain words.</summary>
/// <param name="Id">Which step.</param>
/// <param name="Title">What the step is, in a few words.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Why">One sentence on why the step is in this state.</param>
/// <param name="Detail">What it did or is doing, or null.</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="Action">The catalog action that moves it forward, or null when there is none (it runs on its own, or it waits on another step).</param>
/// <param name="Progress">How far a counted step is, or null.</param>
public sealed record SetupStep(SetupStepId Id, string Title, SetupState State, string Why, string? Detail, SetupError? Error, string? Action, SetupProgress? Progress)
{
    public IReadOnlyList<SetupItem> Items { get; init; } = [];
    public string? Cli { get; init; }
    public IReadOnlyList<SetupPreviewLine>? Preview { get; init; }
    public MapStage? Stage { get; init; }
}

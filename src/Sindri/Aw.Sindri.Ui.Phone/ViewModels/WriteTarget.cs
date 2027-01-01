namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The exact revision and action the person saw before the system prompt appeared.</summary>
internal sealed record WriteTarget(string TargetId, string? ShortSha, string Summary);

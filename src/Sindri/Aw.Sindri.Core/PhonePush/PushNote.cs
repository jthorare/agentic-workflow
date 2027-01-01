namespace Aw.Sindri.Core.PhonePush;

/// <summary>Scrubbed alert text and routing data. Only the opaque install key goes into a silent push.</summary>
public sealed record PushNote(int Waiting, string Tap, PushCategory Category = PushCategory.NeedsYouHighRisk,
    string? Title = null, string? Summary = null, string? Target = null, string? Repo = null, int? PullNumber = null);

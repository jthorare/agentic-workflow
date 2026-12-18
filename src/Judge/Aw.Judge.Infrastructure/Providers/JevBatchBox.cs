namespace Aw.Judge.Infrastructure.Providers;

/// <summary>A 'box' question (Jev 1.14+/1.16): locates a target inside an attached image.</summary>
/// <param name="Instructions">The target description.</param>
internal sealed record JevBatchBox(string Instructions) : JevBatchQuestion(Instructions);

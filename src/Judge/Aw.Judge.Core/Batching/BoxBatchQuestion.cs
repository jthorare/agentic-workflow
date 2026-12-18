namespace Aw.Judge.Core.Batching;

/// <summary>A bounding-box question (Jev 1.14+/1.16): locates the element described by <paramref name="Prompt"/> inside the request's image.</summary>
/// <param name="Key">The question's key.</param>
/// <param name="Prompt">What to locate in the image.</param>
public sealed record BoxBatchQuestion(string Key, string Prompt) : BatchQuestion(Key, Prompt);

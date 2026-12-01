namespace Aw.Meta.Core.Ports;

/// <summary>One producer's feed file of a session.</summary>
/// <param name="Producer">The producer's folder name, the first part of its policy ("context-guard" for policy "context-guard/1").</param>
/// <param name="Text">The file's text; null when the file is there and cannot be read.</param>
public sealed record ProblemFeedFile(string Producer, string? Text);

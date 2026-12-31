namespace Aw.Sindri.Contracts;

/// <summary>The body of POST /sindri/requests (FileRequest).</summary>
/// <param name="Kind">The request's kind.</param>
/// <param name="ItemId">The item it concerns, or null.</param>
/// <param name="Text">What is asked.</param>
public sealed record FileRequestRequest(string Kind, string? ItemId, string Text);

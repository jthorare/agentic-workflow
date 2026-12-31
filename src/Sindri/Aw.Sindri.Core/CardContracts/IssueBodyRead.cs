namespace Aw.Sindri.Core.CardContracts;

/// <summary>One read of a GitHub issue's text.</summary>
/// <param name="Status">What the read came to.</param>
/// <param name="Text">The text, untrusted and unfenced; empty unless the status is <see cref="IssueBodyStatus.Read"/> and the issue has text.</param>
public sealed record IssueBodyRead(IssueBodyStatus Status, string Text = "");

namespace Aw.Sindri.Contracts.Home;

/// <summary>A clarification asked about the decision earlier.</summary>
public sealed record HomeClarificationView(string Text, string By, DateTimeOffset At);

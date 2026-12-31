namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One part of the summary strip: the panel it jumps to and its words ("3 open", "Covers Ph5, REQ-E3", "No doc named"), with the instant a time in them stands for.</summary>
public sealed record ReviewStripPartView(string Panel, string Text, DateTimeOffset? At = null);

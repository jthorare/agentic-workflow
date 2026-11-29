namespace Aw.Meta.Tests.ProblemSync;

/// <summary>One override entry of the state file.</summary>
internal sealed record GuardOverride(string Hash, string At, string Reason = "polling the deploy", string Kind = "unknown");

using Aw.Evidence.Core.Guard;

namespace Aw.Evidence.Core.Publishing;

/// <summary>How a run's evidence will be published.</summary>
/// <param name="Provenance">The effective provenance (a non-local host is never seeded).</param>
/// <param name="Question">Summary line describing what will be published.</param>
/// <param name="LinearUploadAllowed">Whether screenshots will go to the Linear issue.</param>
/// <param name="Files">The screenshots to upload (absolute paths).</param>
/// <param name="Note">Optional note appended to the PR comment.</param>
/// <param name="PrComment">The PR comment body.</param>
public sealed record RunPublishPlan(DbProvenance Provenance, string Question, bool LinearUploadAllowed, IReadOnlyList<string> Files, string? Note, string PrComment);

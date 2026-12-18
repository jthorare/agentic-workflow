namespace Aw.Context.Testing.Linear;

/// <summary>A status update on a project of the stateful fake Linear, read-only.</summary>
/// <param name="Id">The update id (the client's, when projectUpdateCreate sent one).</param>
/// <param name="ProjectId">The project it is on.</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The text as markdown.</param>
/// <param name="User">The author's name.</param>
/// <param name="CreatedAt">When it was created.</param>
public sealed record FakeLinearProjectUpdate(string Id, string ProjectId, string Health, string Body, string User, string CreatedAt);

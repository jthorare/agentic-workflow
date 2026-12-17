namespace Aw.Sindri.Core.Home;

/// <summary>One question a lane asked the owner (meta.db owner_questions; 'aw-meta owner --json' questions[]).</summary>
/// <param name="Number">The question number (q&lt;n&gt;).</param>
/// <param name="AskedBy">Who asked: the lane's session name.</param>
/// <param name="Text">The question.</param>
/// <param name="AskedAt">When it was asked.</param>
/// <param name="Answer">The owner's answer, or null while it is open.</param>
/// <param name="AnsweredAt">When it was answered, or null while it is open.</param>
public sealed record MetaOwnerQuestion(int Number, string AskedBy, string Text, DateTimeOffset AskedAt, string? Answer, DateTimeOffset? AnsweredAt);

namespace Aw.Sindri.Ui.Api;

/// <summary>What Sindri answers to an answered question.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node that asked.</param>
/// <param name="Answer">The answer it took.</param>
/// <param name="AnsweredBy">Who gave it.</param>
internal sealed record QuestionAnsweredView(string Run, string Node, string Answer, string AnsweredBy);

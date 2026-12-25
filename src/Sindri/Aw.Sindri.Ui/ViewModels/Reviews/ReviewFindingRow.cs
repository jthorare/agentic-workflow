namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One finding in the review chat pane.</summary>
/// <param name="Heading">The severity and where.</param>
/// <param name="Summary">What goes wrong, one line.</param>
/// <param name="Body">The suggested comment.</param>
internal sealed record ReviewFindingRow(string Heading, string Summary, string Body);

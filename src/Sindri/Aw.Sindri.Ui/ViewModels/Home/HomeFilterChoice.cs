namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>One choice of a Home filter.</summary>
/// <param name="Value">The value a row must have; null leaves the filter off.</param>
/// <param name="Text">The words.</param>
internal sealed record HomeFilterChoice(string? Value, string Text);

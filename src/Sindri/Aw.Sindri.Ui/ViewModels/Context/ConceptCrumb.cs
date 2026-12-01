namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>One link of the concept breadcrumb: a concept a question's anchors landed in (#2974).</summary>
/// <param name="Id">The concept's id; <see cref="ContextPageViewModel.OpenCrumb"/> opens it.</param>
/// <param name="Name">The concept's name.</param>
/// <param name="Lead">What shows before the name: empty for the first link, the separator for the rest.</param>
internal sealed record ConceptCrumb(string Id, string Name, string Lead);

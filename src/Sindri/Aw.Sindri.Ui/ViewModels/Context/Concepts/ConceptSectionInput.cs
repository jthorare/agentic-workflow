namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>One concept as the sections read it: what it is called, how big it is, when it last changed and whether it is pinned or the "Other" bucket.</summary>
internal sealed record ConceptSectionInput(string Id, string Name, int Files, DateTimeOffset? LastChanged, bool Pinned, bool IsOther);

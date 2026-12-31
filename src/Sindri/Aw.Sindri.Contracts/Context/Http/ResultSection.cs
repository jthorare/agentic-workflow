namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>One section of a result.</summary>
/// <param name="Name">'graph', 'affects', 'decisions', 'code' or 'records'.</param>
/// <param name="Items">Every ranked item of the section, best first.</param>
public sealed record ResultSection(string Name, IReadOnlyList<ResultItem> Items);

using Aw.CodeIndex.Core.Facade;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>The findings of one check and how many of them repeat code inside the branch itself.</summary>
/// <param name="Items">The findings, by path then line.</param>
/// <param name="Inside">The findings whose existing symbol is another new symbol of the branch.</param>
internal sealed record FindingSet(List<DuplicateFinding> Items, int Inside);

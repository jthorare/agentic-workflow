using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>A symbol that may repeat the subject, at the head, and how close it is.</summary>
/// <param name="File">Its file at the head.</param>
/// <param name="Symbol">The symbol.</param>
/// <param name="Similarity">1 for the same shape, else the estimated Jaccard.</param>
internal sealed record Clone(HeadFile File, ParsedSymbol Symbol, double Similarity);

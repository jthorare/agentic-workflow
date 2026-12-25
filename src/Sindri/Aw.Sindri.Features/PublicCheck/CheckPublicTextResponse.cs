using Aw.Sindri.Core.PublicText;

namespace Aw.Sindri.Features.PublicCheck;

/// <summary>The findings, which hold no found text.</summary>
/// <param name="Findings">One per line and rule.</param>
/// <param name="Lines">How many lines were checked.</param>
/// <param name="NamesFrom">The Sindri home the private names came from.</param>
/// <param name="NamesChecked">Whether rule 4 ran.</param>
internal sealed record CheckPublicTextResponse(IReadOnlyList<PublicFinding> Findings, int Lines, bool NamesChecked, string? NamesFrom = null);

using System.Text.Json.Serialization;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetHomeRow;

/// <summary>One Home row with its blocks list.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Row">The row.</param>
public sealed record GetHomeRowResponse(AsOf AsOf, HomeServedRow Row)
{
    /// <summary>On a decision row: what a person needs to settle it, what each action would do and the versions to send back (issue 5251); left out on every other row.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HomeAsk? Ask { get; init; }
}

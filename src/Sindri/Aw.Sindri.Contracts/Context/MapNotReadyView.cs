using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Context;

/// <summary>What the whole map's SND-CONTEXT-030 refusal says about why there is no map to draw: a build is running, or there is none yet. Both members are optional.</summary>
/// <param name="Building">A running build.</param>
/// <param name="NoMap">The no-map facts.</param>
public sealed record MapNotReadyView(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MapBuildingView? Building = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MapNotBuiltView? NoMap = null)
{
    /// <inheritdoc />
    public override string ToString() => "MapNotReadyView(hidden)";
}

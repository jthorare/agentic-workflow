using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The structure measures of one map: numbers for every build, and what they decide (map structure spec §4).</summary>
/// <param name="Isolated">Leaf home features with no link to another feature or a table.</param>
/// <param name="OverCap">Leaf home features holding more than ‘MapChecks.SizeCap’ files.</param>
/// <param name="NoFileEdges">Whether the map has at least 20 features to measure but no file-level depends-on, reads or writes edge at all (imports and data stores not extracted).</param>
/// <param name="Offenders">The five largest features of each measure that trips.</param>
public sealed record MapChecksReport(CheckMeasure Isolated, CheckMeasure OverCap, bool NoFileEdges, IReadOnlyList<CheckOffender> Offenders)
{
    /// <summary>The more severe of the two structural checks.</summary>
    [JsonIgnore]
    public CheckVerdict Verdict => (CheckVerdict)Math.Max((int)Isolated.Verdict, (int)OverCap.Verdict);
}

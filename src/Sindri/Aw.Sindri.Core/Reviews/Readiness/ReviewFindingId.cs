using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>A review finding's id (skills/review/scripts/finding-id.sh: &lt;file-slug&gt;-&lt;problem-slug&gt;): lowercase letters, digits and '-', 1 to 200 characters.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<ReviewFindingId>))]
public readonly partial struct ReviewFindingId : ITypedId<ReviewFindingId, string>
{
    private static Validation Validate(string value) =>
        Shape.IsMatch(value) ? Validation.Ok : Validation.Invalid("A review finding id is lowercase letters, digits and '-', 1 to 200 characters, starting with a letter or digit");

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,199}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}

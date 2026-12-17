using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>The id of a worktree the manager tracks: 'wt_' and 12 lower-case hex digits taken from its path. A release and a remove take this and nothing else, never a path.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<WorktreeId>))]
public readonly partial struct WorktreeId : ITypedId<WorktreeId, string>
{
    private static Validation Validate(string value) =>
        value.Length == 15 && value.StartsWith("wt_", StringComparison.Ordinal) && value[3..].All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'))
            ? Validation.Ok
            : Validation.Invalid("A worktree id is 'wt_' and 12 lower-case hex digits");
}

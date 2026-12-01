using Aw.Kernel;

namespace Aw.Context.Core;

/// <summary>The map key screen's code (#4840: SND-CONTEXT-262).</summary>
public static partial class ContextErrors
{
    /// <summary>SND-CONTEXT-262: a map file's node key, edge end, alias, decision record or override target would be redacted or blocked by the scrubber; the key is the id an answer sends raw, so the file is refused and nothing is written (#4840).</summary>
    public static readonly ErrorDefinition MapKeySecret = new("SND-CONTEXT-262", ErrorKind.Invalid, "A map key looks like a secret");
}

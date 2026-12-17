using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-HEAL-001: 'sindri self-heal draft' could not write the draft under $AW_STATE_DIR/self-heal/drafts/.</summary>
    public static readonly ErrorDefinition SelfHealDraftUnwritable = new("SND-HEAL-001", ErrorKind.Unavailable, "The self-heal draft can't be written");
}

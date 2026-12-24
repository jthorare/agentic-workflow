using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>A shared board's file doesn't fit its format.</summary>
    public static readonly ErrorDefinition BoardDefinitionInvalid = new("SND-BOARD-011", ErrorKind.Invalid, "The shared board file doesn't fit its format");
}

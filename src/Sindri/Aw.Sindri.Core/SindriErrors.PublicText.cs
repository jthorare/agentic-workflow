using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>A shared board's file doesn't fit its format.</summary>
    public static readonly ErrorDefinition BoardDefinitionInvalid = new("SND-BOARD-011", ErrorKind.Invalid, "The shared board file doesn't fit its format");

    /// <summary>The check for public text could not check. A push stops on it, like on a hit.</summary>
    public static readonly ErrorDefinition PublicCheckImpossible = new("SND-PUBLIC-001", ErrorKind.Unavailable, "The text could not be checked");

    /// <summary>The check for public text could not check. A push stops on it, like on a hit.</summary>
    public static readonly ErrorDefinition PublicCheckImpossible = new("SND-PUBLIC-001", ErrorKind.Unavailable, "The text could not be checked");
}

using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-BOARD-409: a board with that name already reads that repo (issue 5044).</summary>
    public static readonly ErrorDefinition BoardNameTaken = new("SND-BOARD-409", ErrorKind.Conflict, "A board with that name already exists for that repo");

    private static ErrorDefinition[] EveryBoards() => [BoardNameTaken];
}

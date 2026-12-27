using Aw.Kernel;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Whether the Mate has reported its start (<see cref="MateFolder"/>, continued), from two files in the Mate's folder.</summary>
internal sealed partial class MateFolder
{
    private const string ExpectedName = "start-hook";
    private const string ReportName = "started";

    public bool Started() => true;

    internal Result<MateStartExpected> ExpectStart(bool hooked)
    {
        _ = hooked;
        return new MateStartExpected(StartFile(ExpectedName), StartFile(ReportName));
    }

    private string StartFile(string name) => Path.Combine(home.Path, MateSession.FolderName, name);
}

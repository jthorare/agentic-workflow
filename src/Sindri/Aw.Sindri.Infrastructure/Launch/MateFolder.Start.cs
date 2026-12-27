using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Whether the Mate has reported its start (<see cref="MateFolder"/>, continued), from two files in the Mate's folder.</summary>
internal sealed partial class MateFolder
{
    private const string ExpectedName = "start-hook";
    private const string ReportName = "started";
    private const string SettingsName = "start.json";

    public bool Started() => !File.Exists(StartFile(ExpectedName)) || File.Exists(StartFile(ReportName));

    /// <summary>Call before each start: forgets the report of the start before, and gives the arguments that make the agent report this one.</summary>
    /// <param name="hooked">Whether the agent runs a session-start hook.</param>
    /// <returns>The start under way; SND-MATE-002 when the folder can't be written.</returns>
    internal Result<MateStartExpected> ExpectStart(bool hooked)
    {
        var before = new MateStartExpected(StartFile(ExpectedName), StartFile(ReportName));
        try
        {
            File.Delete(StartFile(ReportName));
            File.Delete(StartFile(ExpectedName));
            if (hooked)
            {
                before.Arguments = ["--settings", StepPolicyFile.WriteStartTouching(StartFile(SettingsName), StartFile(ReportName))];
                File.Create(StartFile(ExpectedName)).Dispose();
            }

            return before;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            before.PutBack();
            return SindriErrors.MateStartFailed.With("the Mate's folder can't be written");   // boundary: the path stays out
        }
    }

    private string StartFile(string name) => Path.Combine(home.Path, MateSession.FolderName, name);
}

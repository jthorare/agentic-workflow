using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What the Mate's hooks reported (<see cref="MateFolder"/>, continued): its start, from two files in the Mate's folder, and that its last turn ended at a usage limit.</summary>
internal sealed partial class MateFolder
{
    private const string ExpectedName = "start-hook";
    private const string ReportName = "started";
    private const string SettingsName = "start.json";
    private const string LimitName = "limit";

    public bool Started() => !File.Exists(StartFile(ExpectedName)) || File.Exists(StartFile(ReportName));

    /// <summary>Whether the last turn ended at a usage limit; a new prompt and a new start take the mark away (issue 5696).</summary>
    internal bool LimitHit() => File.Exists(StartFile(LimitName));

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
            File.Delete(StartFile(LimitName));
            if (hooked)
            {
                before.Arguments = ["--settings", StepPolicyFile.WriteMate(StartFile(SettingsName), StartFile(ReportName), StartFile(LimitName))];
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

    private string StartFile(string name) => System.IO.Path.Combine(Path, name);
}

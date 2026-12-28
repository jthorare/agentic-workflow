using Aw.Kernel;

namespace Aw.Sindri.Core.Control;

/// <summary>Starts the control plane as a detached background process (port; the planned Launcher seam, §17.20).</summary>
public interface IControlPlaneLauncher
{
    /// <summary>Starts 'sindri serve' detached from this terminal, its output appended to a log file.</summary>
    /// <returns>The started process, or SND-CLI-002 when it can't be started.</returns>
    public Result<ILaunchedProcess> Launch();

    /// <summary>
    /// Whether macOS runs a process in its background class, where a serve answers slowly or not at all while the box is busy.
    /// False on another system, for no such process, and when it can't be read.
    /// </summary>
    /// <param name="pid">The process.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when it is held back.</returns>
    public ValueTask<bool> InBackground(int pid, CancellationToken cancellationToken);
}

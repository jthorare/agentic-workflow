using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>The launch steps and sandboxes behind the sessions a list shows (one place for the two reads, so the list service stays within its dependency limit).</summary>
internal sealed class ListSessionsLaunchFacts(ILaunchViews launches, ISessionSandboxes sandboxes, IViewReader views, ITextScrubber scrubber)
{
    internal ValueTask<IReadOnlyDictionary<LaunchId, LaunchStep>> Steps(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSteps.Of(launches, ids, cancellationToken);

    internal ValueTask<IReadOnlyDictionary<LaunchId, SessionSandbox>> Sandboxes(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSandboxes.Of(launches, sandboxes, ids, cancellationToken);

    internal ValueTask<IReadOnlyDictionary<LaunchId, string>> Names(IReadOnlyDictionary<LaunchId, LaunchStep> steps, CancellationToken cancellationToken) =>
        LaunchNames.Of(views, scrubber, steps, cancellationToken);
}

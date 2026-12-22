using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The Mate's launch id and secret. Only the forwarder inside the control plane holds the secret; the Mate session never sees it, and the disk keeps its hash only.
/// </summary>
/// <param name="Launch">The Mate's launch id.</param>
/// <param name="Secret">The secret the forwarder puts on every call it passes.</param>
public sealed record MateCredentials(LaunchId Launch, LaunchSecret Secret);

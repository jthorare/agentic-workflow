using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Sandbox;

/// <summary>Confirms the one-read secret belongs to the launch before a sandbox receives it.</summary>
public interface ILaunchSandboxContext
{
    /// <summary>Refuse a missing, retired or mismatched proof.</summary>
    public bool Matches(LaunchId launch, string secret);
}

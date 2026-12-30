namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Action that an <see cref="IWorkshopRequestGate"/> applies to an incoming workshop request.</summary>
public enum WorkshopRequestGateAction
{
    /// <summary>Forward the request immediately.</summary>
    Allow = 0,

    /// <summary>Hold the request until the scheduled UTC timestamp.</summary>
    HoldUntil = 1,

    /// <summary>Delay forwarding by a fixed duration.</summary>
    Delay = 2,

    /// <summary>Drop the request without contacting the upstream server.</summary>
    Drop = 3,

    /// <summary>Duplicate the request upstream multiple times.</summary>
    Duplicate = 4,
}

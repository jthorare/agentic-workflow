namespace Aw.Sindri.Core.Remote;

/// <summary>Whether Sindri holds this computer's idle sleep off while the remote port is open, and why not when it doesn't.</summary>
public enum SleepPlan
{
    /// <summary>On power and allowed: idle sleep is held off.</summary>
    KeptAwake,

    /// <summary>'remote.stayAwake' is false in the profile.</summary>
    SwitchedOff,

    /// <summary>On battery.</summary>
    OnBattery,

    /// <summary>This system has no tool that holds idle sleep off.</summary>
    NoTool,
}

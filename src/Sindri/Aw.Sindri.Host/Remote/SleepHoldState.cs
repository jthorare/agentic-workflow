namespace Aw.Sindri.Host.Remote;

/// <summary>The one hold on idle sleep in this process: <see cref="StayAwakeHost"/> writes it, <see cref="SleepPlanner"/> reads it, so status never claims a hold the system refused.</summary>
internal sealed class SleepHoldState
{
    internal ISleepHold? Current { get; set; }
}

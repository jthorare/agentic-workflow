namespace Aw.Sindri.Core.PhonePush;

/// <summary>What came of one send.</summary>
public enum PushResult
{
    /// <summary>Apple took it. That is no promise that the phone shows it.</summary>
    Sent,

    /// <summary>The address is dead: forget it.</summary>
    Gone,

    /// <summary>It didn't get through.</summary>
    Failed,

    /// <summary>This computer has no key, so it sends nothing.</summary>
    Off,
}

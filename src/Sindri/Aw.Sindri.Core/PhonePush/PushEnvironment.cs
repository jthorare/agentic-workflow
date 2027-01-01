namespace Aw.Sindri.Core.PhonePush;

/// <summary>Which of Apple's two servers knows an address.</summary>
public enum PushEnvironment
{
    /// <summary>A development build of the app.</summary>
    Sandbox,

    /// <summary>A released build.</summary>
    Production,
}

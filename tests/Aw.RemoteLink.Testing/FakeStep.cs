namespace Aw.RemoteLink.Testing;

/// <summary>The points of a connect where a fake can stand still, so a test can act while a call waits there.</summary>
public enum FakeStep
{
    /// <summary>Opening the ssh connection.</summary>
    Open,

    /// <summary>Running a command on the computer.</summary>
    Run,

    /// <summary>Opening the port forward.</summary>
    Forward,

    /// <summary>The ready call through the forward.</summary>
    HttpReached,

    /// <summary>The pair call through the forward.</summary>
    HttpPair,

    /// <summary>The credential check through the forward.</summary>
    HttpCheck,

    /// <summary>A credential check that cannot observe cancellation until the test releases it.</summary>
    HttpCheckInFlight,

    /// <summary>Writing to the phone's store.</summary>
    Save,
}

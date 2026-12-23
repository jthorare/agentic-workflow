namespace Aw.RemoteLink.Core;

/// <summary>The answer to a credential check.</summary>
public enum CheckKind
{
    /// <summary>The computer accepted the credential.</summary>
    Ok,

    /// <summary>The computer answered 401: it no longer knows this credential.</summary>
    Lost,

    /// <summary>Nothing answered.</summary>
    NoAnswer,

    /// <summary>Anything else, a 403 or a 503 included. It does not end the phone's access.</summary>
    Other,

    /// <summary>The computer's Sindri said it can't read its own data (503, 'SND-REMOTE-009'). It says nothing about the credential.</summary>
    DataUnreadable,
}

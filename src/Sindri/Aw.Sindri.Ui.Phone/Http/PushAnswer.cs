namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>What came of a call about the notification address.</summary>
internal enum PushAnswer
{
    /// <summary>The computer did it.</summary>
    Done,

    /// <summary>The computer stored the address, and says that it can't send to it.</summary>
    NoKey,

    /// <summary>Its Sindri has no route for this.</summary>
    NoRoute,

    /// <summary>Nothing answered, or it refused.</summary>
    Failed,
}

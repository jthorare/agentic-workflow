namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Asks for the careful way of typing (the chat with any other session, issue 7040), and says afterwards why nothing was typed.</summary>
internal sealed class CarefulTyping
{
    /// <summary>True: the screen couldn't be read, so nothing was typed.</summary>
    public bool Unreadable { get; set; }
}

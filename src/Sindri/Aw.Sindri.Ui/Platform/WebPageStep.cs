namespace Aw.Sindri.Ui.Platform;

/// <summary>What happened to a web page.</summary>
public enum WebPageStep
{
    /// <summary>A page began to load.</summary>
    Started,

    /// <summary>The first of the page arrived, so its address and history are the new ones.</summary>
    Arrived,

    /// <summary>The load ended, well or not.</summary>
    Finished,

    /// <summary>The page could not be loaded.</summary>
    Failed,

    /// <summary>The engine's process for the page ended on its own.</summary>
    Crashed,

    /// <summary>The page wanted to go where it may not. Its address says where; null when that can't be read.</summary>
    Refused,

    /// <summary>The page asked for a message box (alert, confirm or prompt) and got the answer "Cancel".</summary>
    BoxRefused,
}

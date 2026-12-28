namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of a row that has no answer on the phone, by the row's kind: each names what this phone can't do and where it is done.</summary>
internal static class NeedsYouElsewhere
{
    /// <summary>Finds the words for a kind.</summary>
    /// <param name="kind">The row's kind, as Sindri serves it.</param>
    /// <returns>The words. A kind it doesn't know gets the general ones.</returns>
    internal static string Words(string kind) => kind switch
    {
        // why: an agent's own question is answered in its terminal only, never from here
        "agent-asks" => "Only the agent's terminal takes this answer. Open this card on Boards and tap Open terminal, or answer on the computer.",
        "agent-back" => "This phone can't bring an agent back. Do it on the computer, in Needs you.",
        "run-failed" => "This phone can't run it again. Open the run on the computer.",
        "workflow-notify" => "This phone can't clear a note. Dismiss it on the computer, in Needs you.",
        "connection" => "Signing in happens on the computer: open Connections in Sindri.",
        "setup" => "This phone can't set things up. Open setup in Sindri on the computer.",
        "failure" => "This phone can't act on services. Open the service in Sindri on the computer.",
        _ => "Open Sindri on the computer to act on this.",
    };
}

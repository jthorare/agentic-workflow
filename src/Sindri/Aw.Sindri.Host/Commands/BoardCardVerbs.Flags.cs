namespace Aw.Sindri.Host.Commands;

/// <summary>The flags of each 'sindri board card' verb (<see cref="BoardCardVerbs"/>, continued). The usage and the help must name every one.</summary>
internal sealed partial class BoardCardVerbs
{
    /// <summary>The flags a verb takes.</summary>
    internal static string[] Taken(string verb) => verb switch
    {
        "add" => ["--title", "--linear-issue", "--key", "--workspace", "--local-key", "--column", "--json", "--no-start"],
        "link" => ["--pr", "--run", "--session", "--branch", "--evidence", "--primary", "--from", "--version", "--json", "--no-start"],
        "reopen" => ["--reason", "--revert-pr", "--version", "--json", "--no-start"],
        "details" => ["--title", "--notes", "--priority", "--due", "--labels", "--json", "--no-start"],
        "hands-off" => ["--on", "--off", "--version", "--json", "--no-start"],
        "move" => ["--column", "--version", "--json", "--no-start"],
        "remove" or "restore" => ["--version", "--json", "--no-start"],
        "reply" => ["--text", "--stdin", "--reply-id", "--release", "--json", "--no-start"],
        "show" => ["--json", "--no-start", "--fence", "--no-fence"],
        _ => [],
    };
}

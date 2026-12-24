namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>What a setting of a shared board holds.</summary>
public static class BoardSettingType
{
    /// <summary>A number.</summary>
    public const string Number = "number";

    /// <summary>The name of an agent ('none' leaves the line out, so the step takes the owner's order of agents).</summary>
    public const string Agent = "agent";

    /// <summary>The name of a branch.</summary>
    public const string Branch = "branch";

    /// <summary>A command line of this computer.</summary>
    public const string Command = "command";

    /// <summary>One of the setting's own options.</summary>
    public const string Choice = "choice";

    /// <summary>The name of a person or a list of names.</summary>
    public const string Logins = "logins";

    /// <summary>The types that hold a name of this computer; a shared board gives them no value.</summary>
    public static IReadOnlyList<string> Names { get; } = ["repo", "connection", Logins, "team", "state", "label", "path", "link", "text", Branch, Command];

    /// <summary>Every type.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Names, Number, Agent, Choice];
}

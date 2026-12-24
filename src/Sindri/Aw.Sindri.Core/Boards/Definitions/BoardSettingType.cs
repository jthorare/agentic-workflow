namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>What a setting of a shared board holds.</summary>
public static class BoardSettingType
{
    /// <summary>A number.</summary>
    public const string Number = "number";

    /// <summary>The name of an agent ('none' leaves the line out, so the step takes the owner's order of agents).</summary>
    public const string Agent = "agent";

    /// <summary>The types that hold a name of this computer; a shared board gives them no value.</summary>
    public static IReadOnlyList<string> Names { get; } = ["repo", "connection", "logins", "team", "state", "label", "path", "link", "text"];

    /// <summary>Every type.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Names, Number, Agent];
}

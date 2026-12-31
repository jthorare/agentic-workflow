using System.Globalization;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>Names and locations shared by live rows and the session sheet.</summary>
internal static class SessionPresentation
{
    internal static string Host(SessionHostView host) =>
        Known(host.Label) ?? Known(host.Terminal) ?? string.Empty;

    /// <summary>The order of a session's state: asking, then running, idle and anything else.</summary>
    internal static int StateRank(string state) => state switch
    {
        "asking" => 0,
        "running" => 1,
        "idle" => 2,
        _ => 3,
    };

    private static string? Known(string? value) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value, "unknown", StringComparison.OrdinalIgnoreCase) ? null : value;

    internal static string Folder(string path) => Path.GetFileName(path.TrimEnd('/', '\\'));

    internal static string Repo(SessionRowView row) =>
        string.Join(' ', new[] { row.Repo, Folder(row.Worktree ?? string.Empty) }.Where(p => !string.IsNullOrWhiteSpace(p)));

    internal static string Title(SessionRowView row, string? directory = null)
    {
        if (!string.IsNullOrWhiteSpace(row.Title))
        {
            return row.Title;
        }

        var name = Repo(row);
        if (name.Length == 0)
        {
            name = Folder(directory ?? string.Empty);
        }

        var context = TerminalContext(row);
        var time = row.StartedAt?.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var label = string.Join(" · ", new[] { name, context, time }.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase));
        return label.Length == 0 ? row.ProviderLabel : label;
    }

    // Use the session and pane first: two sessions of one repo can even start in the same second.
    private static string TerminalContext(SessionRowView row)
    {
        var host = row.Host;
        if (host.Session is { Length: > 0 } session)
        {
            return host.Pane is { Length: > 0 } pane ? session + " " + pane : session;
        }

        return Known(row.Lane?.Lane) ?? Known(row.Asking?.Tool) ?? Host(host);
    }
}

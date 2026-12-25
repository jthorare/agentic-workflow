using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.PublicText;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.PublicText;

internal sealed class LocalPrivateNames(SindriSettings settings, IProfileSource profiles) : IPrivateNamesSource
{
    private static readonly (string Table, string Any)[] _lookups =
    [
        ("linear_team", "SELECT '1' FROM linear_team LIMIT 1"), ("linear_member", "SELECT '1' FROM linear_member LIMIT 1"), ("linear_label", "SELECT '1' FROM linear_label LIMIT 1"),
        ("linear_state", "SELECT '1' FROM linear_state LIMIT 1"), ("linear_workspace", "SELECT '1' FROM linear_workspace LIMIT 1"),
    ];

    public async ValueTask<Result<PrivateNames>> Read(CancellationToken cancellationToken)
    {
        var loaded = await profiles.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return SindriErrors.PublicCheckImpossible.With($"the Sindri home {settings.Home} has no profile to read private names from (set AW_SINDRI_HOME to the home that holds them; --public-only checks without them, on a computer that did not write the text)");
        }

        var profile = loaded.Value.Profile;
        var names = new PrivateNames { Home = settings.Home };
        FromComputer(profile, names);
        var computer = names.Count;   // what every home knows: the user and the computer
        var linear = FromProfile(profile, names);
        if (await FromRemotes(profile.Repos ?? [], names, cancellationToken).ConfigureAwait(false) is { } unread)
        {
            return unread;
        }

        try
        {
            if (await FromContext(names, linear, cancellationToken).ConfigureAwait(false) is { } missing)
            {
                return missing;
            }

            return names.Count > computer
                ? names
                : SindriErrors.PublicCheckImpossible.With($"the Sindri home {settings.Home} holds no private names (no repo, source or lookup table); set AW_SINDRI_HOME to the home that has them");
        }
        catch (SqliteException e)
        {
            return SindriErrors.PublicCheckImpossible.With($"the context store can't be read ({e.SqliteErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
        }
    }

    private static void FromComputer(SindriProfile profile, PrivateNames names)
    {
        names.AddPerson(Environment.UserName);
        names.Add(Environment.MachineName.Split('.')[0]);
        names.AddPerson(profile.User);
        names.Add(profile.Tenant);
    }

    // returns whether the profile names a Linear source
    private static bool FromProfile(SindriProfile profile, PrivateNames names)
    {
        foreach (var concept in profile.Index?.Concepts ?? [])
        {
            names.Add(concept.Name);
        }

        return FromSources(profile.Context, names);
    }

    private static async Task<Error?> FromRemotes(IReadOnlyList<RepoEntry> repos, PrivateNames names, CancellationToken cancellationToken)
    {
        foreach (var repo in repos)
        {
            Parts(repo.Name, names);
            var remotes = await GitProcess.Run(repo.Path, ["remote", "-v"], cancellationToken).ConfigureAwait(false);
            if (remotes.Exit != 0)
            {
                return SindriErrors.PublicCheckImpossible.With("the git remotes of a repo of the profile can't be read");
            }

            foreach (var url in remotes.Output.Split('\n').Select(static l => l.Split(['\t', ' ']).ElementAtOrDefault(1)))
            {
                Parts(url?.Split(["://", "@"], StringSplitOptions.None)[^1].Replace(':', '/').Split('/', 2).ElementAtOrDefault(1), names);
            }
        }

        return null;
    }

    private static void Parts(string? path, PrivateNames names)
    {
        var bare = path?.TrimEnd('/');
        foreach (var part in (bare?.EndsWith(".git", StringComparison.Ordinal) == true ? bare[..^4] : bare)?.Split('/') ?? [])
        {
            names.Add(part);

            // why: 'gizmo' of 'gizmo-web' names the product alone; a short part such as 'web' names nothing
            foreach (var word in part.Split(['-', '_', '.']).Where(static w => w.Length >= 6))
            {
                names.Add(word);
            }
        }
    }

    // every name under 'context.sources'; returns whether a Linear source is there
    private static bool FromSources(JsonElement? context, PrivateNames names)
    {
        if (context is not { ValueKind: JsonValueKind.Object } section || !section.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        Walk(sources, names);
        return sources.TryGetProperty("linear", out var linear) && linear.ValueKind == JsonValueKind.Object;
    }

    private static void Walk(JsonElement element, PrivateNames names)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject().Where(static p => p.Name is not ("token" or "writeToken" or "host" or "url" or "writeback")))
            {
                Walk(property.Value, names);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Walk(item, names);
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            Parts(element.GetString(), names);
        }
    }

    private async Task<Error?> FromContext(PrivateNames names, bool linear, CancellationToken cancellationToken)
    {
        var path = Path.Combine(settings.Home, "context", "context.db");
        if (!File.Exists(path))
        {
            return linear ? SindriErrors.PublicCheckImpossible.With("the profile names a Linear source, but there is no context store with its lookup tables") : null;
        }

        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var issues = await Strings(connection, "SELECT identifier FROM linear_issue", cancellationToken).ConfigureAwait(false);
            if ((linear || issues.Count > 0) && await Unread(connection, cancellationToken).ConfigureAwait(false) is { } table)
            {
                // why: an empty table says the lists were never read, not that there are no names
                return SindriErrors.PublicCheckImpossible.With($"the Linear lookup table {table} of {settings.Home} is empty, so the private names are not known; that home's Linear sync fills it (sindri index sync linear)");
            }

            issues.ForEach(names.AddTicketPrefix);
            await FromRows(connection, names, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    private static async Task<string?> Unread(SqliteConnection connection, CancellationToken cancellationToken)
    {
        foreach (var (table, any) in _lookups)
        {
            if ((await Strings(connection, any, cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                return table;
            }
        }

        return null;
    }

    private static async Task FromRows(SqliteConnection connection, PrivateNames names, CancellationToken cancellationToken)
    {
        (await Strings(connection, "SELECT key FROM linear_team", cancellationToken).ConfigureAwait(false)).ForEach(names.AddTicketPrefix);
        (await Strings(connection, "SELECT name FROM linear_member UNION SELECT display_name FROM linear_member UNION SELECT author FROM source_record", cancellationToken).ConfigureAwait(false))
            .ForEach(names.AddPerson);
        (await Strings(
            connection,
            "SELECT name FROM linear_team UNION SELECT name FROM linear_label UNION SELECT name FROM linear_state UNION SELECT url_key FROM linear_workspace "
            + "UNION SELECT state_name FROM linear_issue UNION SELECT old_name FROM linear_issue_change UNION SELECT new_name FROM linear_issue_change "
            + "UNION SELECT title FROM source_record WHERE source = 'linear' AND kind = 'project'",
            cancellationToken).ConfigureAwait(false)).ForEach(names.Add);
        foreach (var repo in await Strings(connection, "SELECT DISTINCT repo FROM source_record", cancellationToken).ConfigureAwait(false))
        {
            Parts(repo, names);
        }
    }

    private static async Task<List<string>> Strings(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        var command = connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
#pragma warning disable CA2100 // why: every caller passes a constant of this file
            command.CommandText = sql;
#pragma warning restore CA2100
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var found = new List<string>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (!await reader.IsDBNullAsync(0, cancellationToken).ConfigureAwait(false))
                    {
                        found.Add(reader.GetString(0));
                    }
                }

                return found;
            }
        }
    }
}

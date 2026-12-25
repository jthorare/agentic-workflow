using System.Diagnostics;
using Aw.Sindri.Host.Commands;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Tests.PublicCheck;

/// <summary>A made-up computer: a public clone, a Sindri home with a profile and Linear lookup tables, and a made-up work repo.</summary>
internal sealed class PublicCheckWorld : IDisposable
{
    public PublicCheckWorld()
    {
        Root = Directory.CreateTempSubdirectory("public-check-").FullName;
        Home = Directory.CreateDirectory(Path.Combine(Root, "home")).FullName;
        Clone = Directory.CreateDirectory(Path.Combine(Root, "clone")).FullName;
        Work = Directory.CreateDirectory(Path.Combine(Root, "gizmoworks-app")).FullName;
        _ = Git(Work, "init", "-q", "-b", "main");
        _ = Git(Work, "remote", "add", "origin", "https://github.com/quibbleco/gizmoworks-app.git");
        _ = Directory.CreateDirectory(Path.Combine(Home, "profile"));
        File.WriteAllText(
            Path.Combine(Home, "profile", "profile.yaml"),
            "schemaVersion: 1\n" +
            "user: dev-one\n" +
            "repos:\n" +
            "  - name: quibbleco/gizmoworks-app\n" +
            $"    path: {Work}\n" +
            "context:\n" +
            "  sources:\n" +
            "    linear: { teams: [QZX] }\n" +
            "    slack: { workspace: flimflam, channels: [ { name: snorkel-room } ] }");
        _ = Directory.CreateDirectory(Path.Combine(Home, "context"));
        Lookups(
            "INSERT INTO linear_team VALUES ('t1','QZX','Marmalade')",
            "INSERT INTO linear_member VALUES ('t1','m1','Ada Quorble',NULL)",
            "INSERT INTO linear_label VALUES ('t1','l1','harbor')",
            "INSERT INTO linear_state VALUES ('t1','s1','Waiting On Pangolin')",
            "INSERT INTO linear_workspace VALUES (1,'blorptech')",
            "INSERT INTO linear_issue VALUES ('k1','WVU-7','Zeppelin Review')",
            "INSERT INTO source_record VALUES ('p1','linear','project',NULL,'Operation Nimbus',NULL)",
            "INSERT INTO source_record VALUES ('r1','github','pull','quibbleco/wobble-api','x','kettlebot')");
        _ = Git(Clone, "init", "-q", "-b", "main");
        _ = Git(Clone, "config", "user.name", "Public Name");
        _ = Git(Clone, "config", "user.email", "public@users.noreply.github.com");
        _ = Git(Clone, "remote", "add", "origin", "https://github.com/jthorare/agentic-workflow.git");
    }

    public string Root { get; }

    public string Home { get; }

    public string Clone { get; }

    public string Work { get; }

    /// <summary>Puts a file on the clone's main, which makes its words and matches public.</summary>
    public void Publish(string name, string text)
    {
        Write(Clone, name, text);
        _ = Git(Clone, "add", "-A");
        _ = Git(Clone, "commit", "-q", "-m", "docs: publish");
        _ = Git(Clone, "update-ref", "refs/remotes/origin/main", "HEAD");
    }

    public static void Write(string root, string name, string text)
    {
        var path = Path.Combine(root, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Lookups(params string[] statements)
    {
        using var database = new SqliteConnection($"Data Source={Path.Combine(Home, "context", "context.db")};Pooling=false");
        database.Open();
        string[] tables =
        [
            "linear_team (id, key, name)", "linear_member (team_id, id, name, display_name)", "linear_label (team_id, id, name)", "linear_state (team_id, id, name)",
            "linear_workspace (id, url_key)", "linear_issue (key, identifier, state_name)", "linear_issue_change (old_name, new_name)",
            "source_record (key, source, kind, repo, title, author)",
        ];
        foreach (var sql in tables.Select(static t => "CREATE TABLE IF NOT EXISTS " + t).Concat(statements))
        {
            using var command = database.CreateCommand();
            command.CommandText = sql;
            _ = command.ExecuteNonQuery();
        }
    }

    /// <summary>Runs the CLI in process on this computer and returns the exit code and everything it printed.</summary>
    public async Task<(int Exit, string Output)> Run(params string[] args)
    {
        var (stdout, stderr) = (Console.Out, Console.Error);
        using var said = new StringWriter();
        Console.SetOut(said);
        Console.SetError(said);
        try
        {
            var exit = await CommandTable.Run(args, name => name switch { "AW_SINDRI_HOME" => Home, "AW_STATE_DIR" => Root, _ => null }, TimeProvider.System);
            return (exit, said.ToString());
        }
        finally
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
        }
    }

    public static string Git(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git") { UseShellExecute = false, WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        using var git = Process.Start(start)!;
        var output = git.StandardOutput.ReadToEnd();
        var error = git.StandardError.ReadToEnd();
        git.WaitForExit();
        return git.ExitCode == 0 ? output : throw new InvalidOperationException(error);
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None }))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}

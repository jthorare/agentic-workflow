using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string ExecutableName()
    {
        var exe = Command.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(s => !s.Contains('=', StringComparison.Ordinal))?.Split('/')[^1] ?? "";
        if (!Matches(exe, "^[a-zA-Z0-9._+-]+$"))
        {
            exe = "";
        }

        return exe;
    }

    private JsonObject Problem(string hash, JsonObject? prior, long now)
    {
        var error = Clip(_event.ErrorMessage ?? "", 8192);
        var exe = ExecutableName();
        var (kind, resource) = Classify(error, exe, hash);
        var old = Field(prior, "kind") == kind ? prior : null;
        var count = Number(old, "failures") + 1;
        var eh = Hash(error);
        var (errors, fresh) = ErrorHistory(old, eh);
        resource = Clip(resource, 256);
        return new JsonObject
        {
            ["key"] = $"{Sid}|{kind}|{resource}|{RetryPolicy}",
            ["kind"] = kind,
            ["resource"] = resource,
            ["tool"] = Tool,
            ["exe"] = exe,
            ["failures"] = count,
            ["denies"] = Number(old, "denies"),
            ["advisories"] = Number(old, "advisories"),
            ["wouldDeny"] = Number(old, "wouldDeny"),
            ["firstAt"] = old == null ? Iso(now) : Field(old, "firstAt"),
            ["lastAt"] = Iso(now),
            ["retryAfter"] = kind == "transient" ? Iso(now + WaitSeconds(count)) : "",
            ["authStamp"] = kind == "auth-expired" ? AuthStamp(resource) : "",
            ["inputStamp"] = kind == "bad-args" && Tool == "Bash" ? InputStamp() : "",
            ["errorHash"] = eh,
            ["errorHashes"] = errors,
            ["distinctErrors"] = Number(old, "distinctErrors") + (fresh ? 1 : 0),
        };
    }

    private static (JsonArray Errors, bool Fresh) ErrorHistory(JsonObject? old, string eh)
    {
        var errors = old?["errorHashes"]?.DeepClone() as JsonArray ?? [];
        var fresh = !errors.Any(x => x?.ToString() == eh);
        if (fresh)
        {
            errors.Add((JsonNode)eh);
        }

        if (errors.Count > 16)
        {
            errors.RemoveAt(0);
        }

        return (errors, fresh);
    }

    private (string, string) Classify(string error, string exe, string hash)
    {
        var missing = Capture(error, @"(?i)(?:([\w.+/-]+): command not found|command not found: ([\w.+/-]+))");
        if (missing.Length > 0)
        {
            return ("missing-exe", missing.Split('/')[^1]);
        }

        if (exe.Length > 0 && Matches(error, @"(?i)exit code:? 127\b"))
        {
            return ("missing-exe", exe);
        }

        if (Matches(error, @"(?i)http 401|status 401|bad credentials|token (has )?expired|gh auth login|authentication required|not logged in|unauthorized"))
        {
            var host = Capture(error + " " + Command, @"https?://([\w.-]+)");
            if (host.StartsWith("api.", StringComparison.Ordinal))
            {
                host = host[4..];
            }

            return ("auth-expired", exe == "gh" ? "github.com" : host.Length == 0 ? "unknown-host" : host);
        }
        if (Matches(error, @"(?i)unknown (flag|option|command)|invalid (option|argument)|unrecognized option|usage:"))
        {
            return ("bad-args", hash);
        }

        return ClassifyPath(error, hash);
    }

    private (string, string) ClassifyPath(string error, string hash)
    {
        var path = Capture(error, @"(?:'([^']+)'|([^\s:'""]+)): No such file or directory");
        if (error.Contains("File does not exist", StringComparison.Ordinal))
        {
            path = Field(Args, "file_path");
        }

        if (path.Length > 0)
        {
            return ("missing-path", Resolve(Cwd, path.StartsWith("./", StringComparison.Ordinal) ? path[2..] : path));
        }

        return Matches(error, @"(?i)timed out|timeout|could not resolve host|temporary failure in name resolution|"
            + @"connection (reset|refused)|http\D{0,8}5\d\d|\b50[234]\b|rate limit")
            ? ("transient", hash) : ("unknown", hash);
    }

    private static string Capture(string text, string regex) => Regex.Match(text, regex, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
        .Groups.Cast<Group>().Skip(1).FirstOrDefault(g => g.Success)?.Value ?? "";

}

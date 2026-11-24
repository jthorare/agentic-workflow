using System.Text;
using System.Text.Json;

namespace Aw.Meta.Tests.ProblemSync;

/// <summary>One open problem as the retry guard writes it (docs/hooks/retry-guard.md).</summary>
internal sealed record GuardProblem(
    string Hash,
    string Kind,
    string Resource,
    int Failures = 1,
    int Denies = 0,
    int Advisories = 0,
    string Tool = "Bash",
    string? Key = null,
    string? ErrorHash = null,
    int? DistinctErrors = null,
    string? PlantedErrorText = null);

/// <summary>One override entry of the state file.</summary>
internal sealed record GuardOverride(string Hash, string At, string Reason = "polling the deploy", string Kind = "unknown");

/// <summary>Builds a retry guard state file's text.</summary>
internal static class GuardFiles
{
    internal static string Json(string session, IEnumerable<GuardProblem> problems, IEnumerable<GuardOverride>? overrides = null, int version = 1)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", version);
            writer.WriteString("policy", "retry-guard/1");
            writer.WriteString("session", session);
            writer.WriteString("provider", "claude");
            writer.WriteStartObject("problems");
            foreach (var p in problems)
            {
                writer.WriteStartObject(p.Hash);
                writer.WriteString("key", p.Key ?? session + "|" + p.Kind + "|" + p.Resource + "|retry-guard/1");
                writer.WriteString("kind", p.Kind);
                writer.WriteString("resource", p.Resource);
                writer.WriteString("tool", p.Tool);
                writer.WriteNumber("failures", p.Failures);
                writer.WriteNumber("denies", p.Denies);
                writer.WriteNumber("advisories", p.Advisories);
                if (p.ErrorHash is not null)
                {
                    writer.WriteString("errorHash", p.ErrorHash);
                }

                if (p.DistinctErrors is { } distinct)
                {
                    writer.WriteNumber("distinctErrors", distinct);
                }

                if (p.PlantedErrorText is not null)
                {
                    writer.WriteString("lastError", p.PlantedErrorText);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteStartArray("overrides");
            foreach (var o in overrides ?? [])
            {
                writer.WriteStartObject();
                writer.WriteString("hash", o.Hash);
                writer.WriteString("kind", o.Kind);
                writer.WriteString("reason", o.Reason);
                writer.WriteString("at", o.At);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

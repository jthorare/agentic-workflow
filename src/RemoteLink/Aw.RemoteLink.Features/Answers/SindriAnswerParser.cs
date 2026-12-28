using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.Answers;

/// <summary>
/// Reads what 'sindri remote status --json' and 'sindri remote pair --json' print. A login shell may print a banner before the JSON (an rc file),
/// so the answer is the last standard-output line that starts with a brace; JSON over several lines is read whole.
/// </summary>
internal sealed class SindriAnswerParser : ISindriAnswers
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(AnswersJsonContext.Default);

    public Result<SindriStatus> ReadStatus(string stdout)
    {
        var wire = Read<StatusWire>(stdout);
        if (wire.IsError)
        {
            return wire.Error;
        }

        var status = wire.Value;
        var install = InstallId.Create(status.InstallId);
        return new SindriStatus(status.Enabled, status.Running, status.Listening, status.RemotePort, install.IsSuccess ? install.Value : null, status.ClosedReason) { ClosedCode = status.ClosedCode };
    }

    public Result<PairCode> ReadPairCode(string stdout)
    {
        var wire = Read<PairWire>(stdout);
        if (wire.IsError)
        {
            return wire.Error;
        }

        return string.IsNullOrWhiteSpace(wire.Value.Code)
            ? RemoteLinkErrors.AnswerUnreadable.With("the pair answer has no code")
            : new PairCode(wire.Value.Code);
    }

    private static Result<T> Read<T>(string stdout)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(stdout);
        var line = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(static l => l.StartsWith('{'));
        var last = line is null ? null : AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(line), _json);
        if (last is { IsSuccess: true })
        {
            return last;
        }

        var whole = AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(stdout), _json);
        return whole.IsSuccess ? whole : RemoteLinkErrors.AnswerUnreadable.With("the computer's answer is not JSON this app can read");
    }
}

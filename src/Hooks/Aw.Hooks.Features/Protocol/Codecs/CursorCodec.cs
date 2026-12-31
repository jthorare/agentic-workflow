using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>
/// Cursor Agent protocol codec matching 'config/hooks/adapters/cursor.sh':
/// normalizes Cursor's camelCase events, reads last assistant text from transcripts on 'stop',
/// never reads transcripts on 'afterAgentResponse', and always exits 0 with valid JSON.
/// </summary>
/// <param name="json">Depth-bounded JSON engine.</param>
/// <param name="failOpen">Fail-open log writer.</param>
/// <param name="files">Filesystem port for reading transcript tails.</param>
/// <param name="env">Environment port for 'CURSOR_PROJECT_DIR' and 'CURSOR_TRANSCRIPT_PATH'.</param>
public sealed class CursorCodec(IHookJsonEngine json, IFailOpenLogWriter failOpen, IHookFilesystem files, IHookEnvironment env) : IHookProtocolCodec
{
    private readonly IHookJsonEngine _json = json;
    private readonly IFailOpenLogWriter _failOpen = failOpen;
    private readonly IHookFilesystem _files = files;
    private readonly IHookEnvironment _env = env;

    /// <inheritdoc />
    public ProviderKind Provider => ProviderKind.Cursor;

    /// <inheritdoc />
    public HookEnvelope Decode(string rawInput, HookExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (doc, failed, cause) = CodecJson.ParseHostPayload(rawInput, _json);
        using (doc)
        {
            if (failed && cause is not null)
            {
                _failOpen.Write(new FailOpenRecord("cursor-adapter", cause, ProviderKind.Cursor));
            }

            var root = doc.RootElement;
            var rawEvent = ResolveEventName(root, options);
            var ctx = BuildBaseContext(root, rawEvent, options.RawMode);
            var state = CursorCanonicalWriter.MapEvent(root, ctx);
            var canonicalJson = options.RawMode ? (failed ? "{}" : rawInput) : CursorCanonicalWriter.WriteCanonical(root, state, _json);

            return new HookEnvelope
            {
                Provider = ProviderKind.Cursor,
                Event = state.EventKind,
                RawEventName = rawEvent,
                CanonicalJson = canonicalJson,
                SessionId = CodecJson.ParseSafeId(state.SessionId),
                WorkingDirectory = state.Cwd,
                ToolName = state.ToolName,
                OriginalToolName = CodecJson.GetString(root, "tool_name"),
                Command = state.Command,
                RawOriginalToolInputJson = ExtractRawObjectToolInput(root),
                ErrorMessage = state.ErrorMessage,
                IsInterrupt = state.IsInterrupt,
                Prompt = CodecJson.GetString(root, "prompt"),
                LastAssistantMessage = state.LastAssistantMessage,
                StopHookActive = state.StopHookActive,
                TranscriptPath = state.CanonicalTranscriptPath,
                RewriteAllowed = rawEvent == "preToolUse",
                InputFailOpenLogged = failed,
            };
        }
    }

    /// <inheritdoc />
    public EncodedHookOutput Encode(HookEnvelope envelope, HookDecision decision, string? hookLabel)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(decision);

        if (decision.IsFailOpen)
        {
            return new EncodedHookOutput(0, CursorOutputEncoder.DefaultOutput(envelope.RawEventName), decision.StderrText ?? string.Empty);
        }

        var outputJson = CursorOutputEncoder.Encode(envelope, decision, hookLabel ?? "aw-hook", _json);
        var stderr = decision.ExitedTwo ? string.Empty : decision.StderrText ?? string.Empty;
        return new EncodedHookOutput(0, outputJson, stderr);
    }

    /// <inheritdoc />
    public EncodedHookOutput EncodeFailOpen(HookEventKind? eventKind, string? rawEventName)
    {
        var ev = !string.IsNullOrEmpty(rawEventName)
            ? rawEventName
            : eventKind is { } kind ? HookEventKindNames.ToProviderEventName(ProviderKind.Cursor, kind) : string.Empty;
        return new EncodedHookOutput(0, CursorOutputEncoder.DefaultOutput(ev), string.Empty);
    }

    private CursorBaseContext BuildBaseContext(JsonElement root, string rawEvent, bool rawMode)
    {
        var sid = CodecJson.GetString(root, "conversation_id") ?? CodecJson.GetString(root, "session_id");
        var promptId = CodecJson.GetString(root, "generation_id");
        var transcript = CodecJson.NullIfEmpty(CodecJson.GetString(root, "transcript_path"))
            ?? CodecJson.NullIfEmpty(_env.GetVariable("CURSOR_TRANSCRIPT_PATH"));
        var cwd = CodecJson.NullIfEmpty(CodecJson.GetString(root, "cwd"))
            ?? CodecJson.FirstStringInArray(root, "workspace_roots")
            ?? CodecJson.NullIfEmpty(_env.GetVariable("CURSOR_PROJECT_DIR"));
        var lastText = !rawMode && rawEvent == "stop"
            ? CodecJson.NullIfEmpty(_files.ReadLastCursorAssistantText(transcript))
            : null;
        return new CursorBaseContext(rawEvent, sid, promptId, cwd, transcript, lastText);
    }

    private static string ResolveEventName(JsonElement root, HookExecutionOptions options)
    {
        if (!string.IsNullOrEmpty(options.ExplicitEventName))
        {
            return options.ExplicitEventName;
        }

        return CodecJson.GetString(root, "hook_event_name") is { Length: > 0 } fromJson
            ? fromJson
            : (options.Event is { } ev ? HookEventKindNames.ToProviderEventName(ProviderKind.Cursor, ev) : string.Empty);
    }

    private static string? ExtractRawObjectToolInput(JsonElement root) =>
        root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object ? ti.GetRawText() : null;
}

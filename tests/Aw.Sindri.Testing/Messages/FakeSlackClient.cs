using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Testing.Messages;

/// <summary>
/// The in-memory <see cref="ISlackClient"/>: auth.test answers from a table of tokens; an unknown token is SND-MSG-002, like Slack's 'invalid_auth'. It counts
/// every call, so a test can prove a refusal happened before any call. <see cref="SlackClientContract"/> holds it to the real client's behaviour.
/// </summary>
public sealed class FakeSlackClient : ISlackClient
{
    private readonly Dictionary<string, Result<SlackAuth>> _tokens = new(StringComparer.Ordinal);

    /// <summary>How many calls reached the fake.</summary>
    public int Calls { get; private set; }

    /// <summary>Makes auth.test answer <paramref name="auth"/> for <paramref name="token"/>.</summary>
    /// <param name="token">The token.</param>
    /// <param name="auth">What auth.test says.</param>
    /// <returns>This fake.</returns>
    public FakeSlackClient Knows(string token, SlackAuth auth)
    {
        _tokens[token] = auth;
        return this;
    }

    /// <summary>Makes auth.test fail with <paramref name="error"/> for <paramref name="token"/>.</summary>
    /// <param name="token">The token.</param>
    /// <param name="error">The error, such as SND-MSG-019.</param>
    /// <returns>This fake.</returns>
    public FakeSlackClient Fails(string token, Error error)
    {
        _tokens[token] = error;
        return this;
    }

    /// <inheritdoc />
    public ValueTask<Result<SlackAuth>> AuthTest(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        Calls++;
        return ValueTask.FromResult(_tokens.TryGetValue(token, out var answer)
            ? answer
            : SindriErrors.MessagesTokenInvalid.With("Slack's auth.test answered ok:false (invalid_auth). Make a new token, then sindri messages connect."));
    }
}

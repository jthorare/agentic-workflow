using System.Security.Cryptography;
using System.Text;

namespace Aw.Kernel;

/// <summary>
/// The last good answer per address of one HTTP API, for conditional requests (#7044: GitHub doesn't count an answer of "not changed"). The caller sends the kept <see cref="KeptAnswer{T}.Tag"/> with its request
/// and uses the kept value only when the server answers that it still holds, so a kept answer is never older than a fresh one. The answers belong to one sign-in: another one empties the store.
/// Past the size limit the answer that was used longest ago goes first. Safe for concurrent use.
/// </summary>
/// <typeparam name="T">What the caller made of an answer.</typeparam>
/// <param name="maxBytes">The most all answers may take together.</param>
/// <param name="maxAnswerBytes">The most one answer may take; a larger one isn't kept.</param>
public sealed class KeptAnswers<T>(long maxBytes, long maxAnswerBytes)
    where T : notnull
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, LinkedListNode<(string Address, KeptAnswer<T> Answer)>> _byAddress = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Address, KeptAnswer<T> Answer)> _byUse = new();   // the longest unused first
    private string? _owner;
    private long _bytes;

    /// <summary>The answer kept for an address. A sign-in other than the last one empties the store first.</summary>
    /// <param name="signIn">The credential the request carries; only its digest is held.</param>
    /// <param name="address">The address, with everything that changes the answer's form.</param>
    /// <returns>The kept answer, or null.</returns>
    public KeptAnswer<T>? Find(string signIn, string address)
    {
        var owner = Digest(signIn);
        lock (_gate)
        {
            if (!string.Equals(_owner, owner, StringComparison.Ordinal))
            {
                _byAddress.Clear();
                _byUse.Clear();
                _bytes = 0;
                _owner = owner;
            }

            if (!_byAddress.TryGetValue(address, out var node))
            {
                return null;
            }

            _byUse.Remove(node);
            _byUse.AddLast(node);
            return node.Value.Answer;
        }
    }

    /// <summary>Keeps an answer in place of the one before it. An answer to a sign-in that was replaced meanwhile isn't kept.</summary>
    /// <param name="signIn">The credential the request carried.</param>
    /// <param name="address">The address, as in <see cref="Find"/>.</param>
    /// <param name="answer">The answer.</param>
    public void Keep(string signIn, string address, KeptAnswer<T> answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var owner = Digest(signIn);
        lock (_gate)
        {
            if (!string.Equals(_owner, owner, StringComparison.Ordinal))
            {
                return;
            }

            Remove(address);
            if (answer.Bytes > maxAnswerBytes)
            {
                return;
            }

            _byAddress[address] = _byUse.AddLast((address, answer));
            _bytes += answer.Bytes;
            while (_bytes > maxBytes && _byUse.First is { } oldest)
            {
                Remove(oldest.Value.Address);
            }
        }
    }

    /// <summary>Forgets the answer of an address, such as one the server has refused since.</summary>
    /// <param name="signIn">The credential the request carried.</param>
    /// <param name="address">The address, as in <see cref="Find"/>.</param>
    public void Drop(string signIn, string address)
    {
        var owner = Digest(signIn);
        lock (_gate)
        {
            if (string.Equals(_owner, owner, StringComparison.Ordinal))
            {
                Remove(address);
            }
        }
    }

    private static string Digest(string signIn) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(signIn)));

    private void Remove(string address)
    {
        if (_byAddress.Remove(address, out var node))
        {
            _byUse.Remove(node);
            _bytes -= node.Value.Answer.Bytes;
        }
    }
}

namespace Aw.Redaction;

// Which names and values a saved record must not keep. Stricter than the redactor's: a log line may show "password: hunter2" while
// someone reads it, a saved record may not.
internal static class SavedNames
{
    // Letters and digits only, lower case: "Session-Id", "session_id" and "sessionId" are one name.
    private static readonly HashSet<string> _secret = new(StringComparer.Ordinal)
    {
        "auth", "authorization", "proxyauthorization", "cookie", "setcookie", "sid", "sig", "otp", "pin", "jwt", "pass", "ssn", "cvv", "cvc",
        "sess", "session", "cardnumber", "assertion", "samlresponse",
    };

    // A name that holds one of these is secret too: "PHPSESSID", "x-csrf", "request_signature".
    private static readonly string[] _parts = ["sessid", "sessionid", "sessionkey", "sessioncookie", "csrf", "xsrf", "signature", "password", "passwd", "secret"];

    // What a query or a form means by these is a secret; in a JSON body they are too often a number of an error or the key of a list.
    private static readonly HashSet<string> _inQueries = new(StringComparer.Ordinal) { "code", "key", "state", "nonce", "ticket" };

    public static bool IsSecret(IRedactor redactor, string name)
    {
        var plain = string.Concat(name.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
        return _secret.Contains(plain) || plain.EndsWith("session", StringComparison.Ordinal) || _parts.Any(p => plain.Contains(p, StringComparison.Ordinal)) || redactor.IsSecretName(name);
    }

    public static bool IsSecretInQuery(IRedactor redactor, string name) => _inQueries.Contains(name.ToLowerInvariant()) || IsSecret(redactor, name);
}

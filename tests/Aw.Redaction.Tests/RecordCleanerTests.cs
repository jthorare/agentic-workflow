namespace Aw.Redaction.Tests;

/// <summary>Every value is synthetic. A random one is assembled from parts, as in <see cref="Shapes"/>.</summary>
[Trait("Lane", "unit")]
public sealed class RecordCleanerTests
{
    private const string Out = ScrubResult.SecretFieldText;

    // Random enough to be one that a program made, and of no kind that a rule names.
    private const string Random = "q7Rk2mX9pL4v" + "T8wZ1cN6bY3h";

    private static readonly RecordCleaner _cleaner = RecordCleaner.Default;

    [Fact]
    public void Constructor_rejects_a_missing_redactor() =>
        Assert.Throws<ArgumentNullException>("redactor", () => new RecordCleaner(null!));

    [Theory]
    [InlineData("Cookie: sid=\"private\"; theme=dark\r\nnext", "Cookie: " + Out + "\r\nnext")]
    [InlineData("Authorization: Digest username=\"demo\", response=\"hidden\"", "Authorization: " + Out)]
    [InlineData("{Authorization:  \"private\", page: 2}", "{Authorization:  " + Out + ", page: 2}")]
    [InlineData("{\"Cookie\":\"sid=private\",\"page\":2}", "{\"Cookie\":" + Out + ",\"page\":2}")]
    [InlineData("password='can\\'t show this' end", "password=" + Out + " end")]
    [InlineData("GET /?code=abc[1]def&next=2", "GET /?code=" + Out + "&next=2")]
    [InlineData("PasswordResetException: password=hunter2", "PasswordResetException: password=" + Out)]
    [InlineData("PasswordStore.cs:private", "PasswordStore.cs:" + Out)]
    [InlineData("password: hunter2", "password: " + Out)]
    [InlineData("Password=\"hunter 2\" then", "Password=" + Out + " then")]
    [InlineData("{\"apiKey\":\"abc123\",\"page\":2}", "{\"apiKey\":" + Out + ",\"page\":2}")]
    [InlineData("csrf_token=ab12&next=1", "csrf_token=" + Out + "&next=1")]
    [InlineData("Cookie: sid=abc; theme=dark", "Cookie: " + Out)]
    [InlineData("> Authorization: Token abc def", "> Authorization: " + Out)]
    [InlineData("GET /back?code=4abc&page=2 done", "GET /back?code=" + Out + "&page=2 done")]
    [InlineData("postgres://app:" + "pw@localhost/db", "postgres://" + Out + "@localhost/db")]
    [InlineData("got " + Random + " back", "got " + Out + " back")]
    [InlineData("error: password=abc", "error: password=" + Out)]
    [InlineData("url:redirect=/a?session=abc", "url:redirect=/a?session=" + Out)]
    public void Text_takes_a_secret_out(string text, string clean) => Assert.Equal(clean, _cleaner.Text(text).Text);

    [Theory]
    [InlineData("The sign-in button stays grey after I type my name.")]
    [InlineData("Failed at src/Components/Checkout2/OrderSummaryPanel.tsx line 40")]
    [InlineData("commit 0123456789abcdef0123456789abcdef01234567")]
    [InlineData("order 7f9c24e5-1b1a-4a0b-9d2e-5c3f8a6b1e42 was not found")]
    [InlineData("GET /items?page=2&sort=name 200 in 14ms")]
    [InlineData("InternalServerErrorExceptionHandlerMiddleware2 threw")]
    [InlineData("see the-release-notes-of-2026-12-28-and-2027 first")]
    [InlineData("request_id=7f9c24e5-1b1a-4a0b-9d2e-5c3f8a6b1e42")]
    [InlineData("trace_id=abcdef0123456789abcdef0123456789")]
    [InlineData("GET /orders?id=7f9c24e5-1b1a-4a0b-9d2e-5c3f8a6b1e42")]
    [InlineData("order-7f9c24e5-1b1a-4a0b-9d2e-5c3f8a6b1e42")]
    [InlineData("SessionStore.cs:42")]
    [InlineData("PasswordStore.cs:42")]
    [InlineData("SessionTimeoutError: request took 30s")]
    [InlineData("PasswordResetException: request timed out")]
    public void Text_keeps_what_is_no_secret(string text) => Assert.Equal(text, _cleaner.Text(text).Text);

    [Fact]
    public void Text_runs_the_rules_of_the_redactor() =>
        Assert.Equal("key [REDACTED:aws-access-key] here", _cleaner.Text("key " + Shapes.Aws("AKIA") + " here").Text);

    [Fact]
    public void Lines_takes_out_a_key_of_many_lines()
    {
        var clean = _cleaner.Lines(["start", .. Shapes.Pem("-----END RSA PRIV" + "ATE KEY-----").Split('\n'), "stop"]).Text;

        Assert.Equal("start\n[REDACTED:private-key]\nstop", clean);
    }

    [Theory]
    [InlineData("Content-Type", "application/json", "Content-Type: application/json")]
    [InlineData("Authorization", "Bearer x", "Authorization: " + Out)]
    [InlineData("X-Anything-New", "plain", "X-Anything-New: " + Out)]
    [InlineData("cookie", "sid=abc; theme=dark", "cookie: sid=" + Out + "; theme=" + Out)]
    [InlineData("Set-Cookie", "sid=abc; Path=/; HttpOnly", "Set-Cookie: sid=" + Out + "; Path=/; HttpOnly")]
    [InlineData("Cookie", "abcdef", "Cookie: " + Out)]
    [InlineData("Location", "/app#/callback?code=4abc&state=xyz", "Location: /app#/callback?code=" + Out + "&state=" + Out)]
    [InlineData("Referer", "/app#/callback?%63ode=4abc&page=2", "Referer: /app#/callback?%63ode=" + Out + "&page=2")]
    [InlineData("Location", "/done?token=abc", "Location: /done?token=" + Out)]
    [InlineData("Referer", "http://localhost:3000/a?sig=abc#access_token=x", "Referer: http://localhost:3000/a?sig=" + Out + "#access_token=" + Out)]
    public void Header_keeps_a_value_only_when_the_name_is_known_to_be_harmless(string name, string value, string clean) =>
        Assert.Equal(clean, _cleaner.Header(name, value).Text);

    [Theory]
    [InlineData("http://me:" + "pw@localhost:3000/a", "http://" + Out + "@localhost:3000/a")]
    [InlineData("/a?page=2&session=abc", "/a?page=2&session=" + Out)]
    [InlineData("/reset/" + Random + "/done", "/reset/" + Out + "/done")]
    [InlineData("/a?pass%77ord=abc", "/a?pass%77ord=" + Out)]
    [InlineData("/app#/callback?code=4abc&state=xyz", "/app#/callback?code=" + Out + "&state=" + Out)]
    [InlineData("/app?page=2#/callback?%63ode=4abc&next=1", "/app?page=2#/callback?%63ode=" + Out + "&next=1")]
    [InlineData("/app#code=abc?def&next=1", "/app#code=" + Out + "&next=1")]
    [InlineData("/a#/home", "/a#/home")]
    public void Url_keeps_the_names_and_takes_the_secrets(string url, string clean) => Assert.Equal(clean, _cleaner.Url(url).Text);

    [Theory]
    [InlineData("name=Ada&password=x&remember=true", "name=Ada&password=" + Out + "&remember=true")]
    [InlineData("state=abc&q=red+shoes&empty=&flag", "state=" + Out + "&q=red+shoes&empty=&flag")]
    [InlineData("ref=" + Random, "ref=" + Out)]
    [InlineData("ref=q7Rk2mX9%70L4vT8w" + "Z1cN6bY3h", "ref=" + Out)]
    public void Form_takes_a_value_by_name_and_by_shape(string pairs, string clean) => Assert.Equal(clean, _cleaner.Form(pairs).Text);

    [Fact]
    public void Json_keeps_ordinary_fields_that_contain_sess()
    {
        const string Json = """{"sessions":[1,2],"sessionCount":2,"assessment":{"ok":true}}""";

        Assert.Equal(Json, _cleaner.Json(Json).Text);
    }

    [Theory]
    [InlineData("PHPSESSID")]
    [InlineData("session")]
    [InlineData("session_id")]
    [InlineData("x-csrf")]
    [InlineData("xsrf")]
    [InlineData("request_signature")]
    [InlineData("passwd")]
    [InlineData("clientSecret")]
    public void Form_hides_short_values_with_secret_names(string name) =>
        Assert.Equal(name + "=" + Out, _cleaner.Form(name + "=x").Text);

    [Theory]
    [InlineData("code")]
    [InlineData("state")]
    [InlineData("nonce")]
    [InlineData("ticket")]
    [InlineData("key")]
    public void Query_specific_names_stay_visible_in_json(string name)
    {
        var json = $$"""{"{{name}}":"x"}""";

        Assert.Equal(json, _cleaner.Json(json).Text);
        Assert.Equal("?" + name + "=" + Out, _cleaner.Url("?" + name + "=x").Text);
    }

    [Fact]
    public void Json_takes_a_field_by_name_whatever_it_holds()
    {
        var clean = _cleaner.Json("""{"user":"Ada","password":12,"credentials":{"a":"b"},"items":[{"session_id":"s","count":3,"ok":true,"none":null}]}""").Text;

        Assert.Equal($$"""{"user":"Ada","password":"{{Out}}","credentials":"{{Out}}","items":[{"session_id":"{{Out}}","count":3,"ok":true,"none":null}]}""", clean);
    }

    [Fact]
    public void Json_takes_a_value_and_a_field_name_by_shape() =>
        Assert.Equal($$"""{"ref":"{{Out}}","{{Out}}":1,"note":"password: {{Out}}"}""", _cleaner.Json($$"""{"ref":"{{Random}}","{{Random}}":1,"note":"password: hunter2"}""").Text);

    [Theory]
    [InlineData("{\"password\":\"abc", "{\"password\":" + Out)]
    [InlineData("password=abc", "password=" + Out)]
    [InlineData("", "")]
    public void Json_cleans_what_is_no_JSON_as_text(string body, string clean) => Assert.Equal(clean, _cleaner.Json(body).Text);

    [Fact]
    public void A_text_that_takes_too_long_is_blocked()
    {
        var cleaner = new RecordCleaner(new SlowRedactor());

        Assert.Equal(ScrubResult.BlockedText, cleaner.Text("anything").Text);
    }

    [Fact]
    public void Only_the_cleaner_makes_a_clean_text() => Assert.Empty(typeof(Cleaned).GetConstructors());

    private sealed class SlowRedactor : IRedactor
    {
        public ScrubResult Scrub(string text) => throw new System.Text.RegularExpressions.RegexMatchTimeoutException();

        public bool IsSecretName(string name) => false;
    }
}

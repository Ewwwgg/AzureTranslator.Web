using System.Net;
using System.Text;
using System.Text.Json;
using AzureTranslator.Web.Translation;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

const string StandardEndpoint = "https://api.cognitive.microsofttranslator.com/";
const string Key = "test-placeholder-key";
const string Region = "test-region";
const string Input = "Привіт, світе!";
const string Output = "Hello, world!";
const string WithDetection = """[{"detectedLanguage":{"language":"uk","score":0.98},"translations":[{"text":"Hello, world!","to":"en"}]}]""";
const string WithoutDetection = """[{"translations":[{"text":"Hello, world!","to":"en"}]}]""";

var checks = new (string Name, Func<Task> Run)[]
{
    ("auto mode omits from, POST body and headers match, detection is parsed", async () =>
    {
        using var http = new HttpClient(new Stub(async (message, token) =>
        {
            Equal(HttpMethod.Post, message.Method);
            Equal("\u002ftranslate", message.RequestUri!.AbsolutePath);
            var query = QueryHelpers.ParseQuery(message.RequestUri.Query);
            Equal("3.0", query["api-version"].ToString());
            Equal("en", query["to"].ToString());
            Equal("plain", query["textType"].ToString());
            Equal("NoAction", query["profanityAction"].ToString());
            Check(!query.ContainsKey("from") && !query.ContainsKey("profanityMarker"), "Unexpected optional query parameter");
            Equal(Key, message.Headers.GetValues("Ocp-Apim-Subscription-Key").Single());
            Equal(Region, message.Headers.GetValues("Ocp-Apim-Subscription-Region").Single());
            Equal("application/json", message.Content!.Headers.ContentType!.MediaType!);
            using var doc = JsonDocument.Parse(await message.Content.ReadAsStringAsync(token));
            Equal(1, doc.RootElement.GetArrayLength());
            Equal(Input, doc.RootElement[0].GetProperty("Text").GetString()!);
            return Json(WithDetection);
        }));
        var translated = await Client(http).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default);
        Equal(new TranslationResult(Output, "uk", 0.98), translated);
    }),
    ("explicit source, Marked/Asterisk, custom-resource route", async () =>
    {
        using var http = new HttpClient(new Stub((message, _) =>
        {
            Equal("/translator/text/v3.0/translate", message.RequestUri!.AbsolutePath);
            var query = QueryHelpers.ParseQuery(message.RequestUri.Query);
            Equal("uk", query["from"].ToString());
            Equal("Marked", query["profanityAction"].ToString());
            Equal("Asterisk", query["profanityMarker"].ToString());
            return Task.FromResult(Json(WithoutDetection));
        }));
        var translated = await Client(http, endpoint: "https://sample.cognitiveservices.azure.com").TranslateAsync(
            new(Input, "uk", "en", ProfanityMode.Mask), default);
        Equal(new TranslationResult(Output, null, null), translated);
    }),
    ("Deleted, literal auto also omitted, full route not appended twice, region optional", async () =>
    {
        using var http = new HttpClient(new Stub((message, _) =>
        {
            Equal("/translator/text/v3.0/translate", message.RequestUri!.AbsolutePath);
            var query = QueryHelpers.ParseQuery(message.RequestUri.Query);
            Check(!query.ContainsKey("from") && !query.ContainsKey("profanityMarker"), "Unexpected optional query parameter");
            Equal("Deleted", query["profanityAction"].ToString());
            Check(!message.Headers.Contains("Ocp-Apim-Subscription-Region"), "Unnecessary region header");
            return Task.FromResult(Json("""[{"translations":[{"text":"","to":"en"}]}]"""));
        }));
        var translated = await Client(http, endpoint: "https://sample.cognitiveservices.azure.com/translator/text/v3.0/translate", region: null)
            .TranslateAsync(new(Input, "auto", "en", ProfanityMode.Delete), default);
        Equal("", translated.Text);
    }),
    ("400 response maps to a generic invalid request message", () => Error(HttpStatusCode.BadRequest, "не прийняв запит")),
    ("401 response never includes response body or credential", () => Error(HttpStatusCode.Unauthorized, "облікові дані")),
    ("403 response maps to auth error", () => Error(HttpStatusCode.Forbidden, "облікові дані")),
    ("404 response maps to endpoint error", () => Error(HttpStatusCode.NotFound, "Не знайдено endpoint")),
    ("429 response maps to rate limit", () => Error(HttpStatusCode.TooManyRequests, "ліміту")),
    ("503 response maps to unavailable", () => Error(HttpStatusCode.ServiceUnavailable, "тимчасово недоступний")),
    ("malformed JSON is rejected", () => ReadError("not JSON")),
    ("JSON with no translation is rejected", () => ReadError("""[{"translations":[]}]""")),
    ("HTTP timeout is translated, not confused with caller cancellation", async () =>
    {
        using var http = new HttpClient(new Stub(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        })) { Timeout = TimeSpan.FromMilliseconds(30) };
        await ExpectSafeError(Client(http).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default), "не відповів вчасно");
    }),
    ("caller cancellation is preserved", async () =>
    {
        using var cancel = new CancellationTokenSource();
        using var http = new HttpClient(new Stub((_, ct) =>
        {
            cancel.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(ct);
        }));
        try
        {
            await Client(http).TranslateAsync(new(Input, null, "en", ProfanityMode.None), cancel.Token);
            throw new InvalidOperationException("Expected caller cancellation");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
    }),
    ("transport exception is translated without disclosing exception details", async () =>
    {
        using var http = new HttpClient(new Stub((_, _) => throw new HttpRequestException("private-detail")));
        await ExpectSafeError(Client(http).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default), "Не вдалося підключитися");
    }),
    ("unsafe endpoint and missing key reject before network activity", async () =>
    {
        using var http = new HttpClient(new Stub((_, _) => throw new Exception("Request unexpectedly sent")));
        foreach (var endpoint in new[] { "http://example.com", "https://user@example.com", "https://example.com?q=1", "https://127.0.0.1" })
            await ExpectSafeError(Client(http, endpoint).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default), "Налаштуйте");
        await ExpectSafeError(Client(http, key: null).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default), "Налаштуйте");
    }),
    ("blank, too-long and malformed language requests reject before network", async () =>
    {
        using var http = new HttpClient(new Stub((_, _) => throw new Exception("Request unexpectedly sent")));
        var azure = Client(http);
        await ExpectSafeError(azure.TranslateAsync(new("  ", null, "en", ProfanityMode.None), default), "5000");
        await ExpectSafeError(azure.TranslateAsync(new(new('x', 5001), null, "en", ProfanityMode.None), default), "5000");
        await ExpectSafeError(azure.TranslateAsync(new(Input, "uk&to=ru", "en", ProfanityMode.None), default), "коректну мову");
    })
};

var failures = 0;
foreach (var (name, run) in checks)
{
    try { await run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception exc) { failures++; Console.Error.WriteLine($"FAIL {name}: {exc}"); }
}
Console.WriteLine($"{checks.Length - failures}/{checks.Length} Azure HTTP client checks passed (in-process test handler; no live Azure calls).");
return failures == 0 ? 0 : 1;

static AzureTranslatorClient Client(HttpClient http, string endpoint = StandardEndpoint, string? region = Region, string? key = Key)
{
    IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Translator:Endpoint"] = endpoint,
        ["Translator:Key"] = key,
        ["Translator:Region"] = region
    }).Build();
    return new(http, config);
}

static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) => new(status)
{
    Content = new StringContent(body, Encoding.UTF8, "application/json")
};

static async Task Error(HttpStatusCode status, string words)
{
    using var http = new HttpClient(new Stub((_, _) => Task.FromResult(Json("""{"error":{"message":"private-detail"}}""", status))));
    await ExpectSafeError(Client(http).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default), words);
}

static async Task ReadError(string body)
{
    using var http = new HttpClient(new Stub((_, _) => Task.FromResult(Json(body))));
    await ExpectSafeError(Client(http).TranslateAsync(new(Input, null, "en", ProfanityMode.None), default), "неочікувану відповідь");
}

static async Task ExpectSafeError(Task<TranslationResult> task, string messagePart)
{
    try { await task; throw new InvalidOperationException("Expected TranslationException"); }
    catch (TranslationException e)
    {
        Check(e.Message.Contains(messagePart, StringComparison.Ordinal), e.Message);
        Check(!e.Message.Contains(Key) && !e.Message.Contains("private-detail"), "Sensitive data leaked");
    }
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Equal<T>(T expected, T actual) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected '{expected}', got '{actual}'");

sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        responder(request, cancellationToken);
}

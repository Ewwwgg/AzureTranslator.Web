using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace AzureTranslator.Web.Translation;

public sealed class AzureTranslatorClient(HttpClient client, IConfiguration configuration) : ITranslator
{
    private const string AuthError = "Azure Translator не прийняв облікові дані. Перевірте ключ, регіон і адресу ресурсу.";
    private const string NetworkError = "Не вдалося підключитися до Azure Translator. Спробуйте пізніше.";
    private const string FormatError = "Azure Translator повернув неочікувану відповідь.";

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 5_000)
            throw new TranslationException("Введіть від 1 до 5000 символів.");
        var source = string.Equals(request.Source, "auto", StringComparison.OrdinalIgnoreCase) ? null : request.Source;
        if (!IsLanguageCode(request.Target) || (source is not null && !IsLanguageCode(source)))
            throw new TranslationException("Виберіть коректну мову перекладу.");

        var settings = configuration.GetSection("Translator");
        var key = settings["Key"];
        var region = settings["Region"];
        if (string.IsNullOrWhiteSpace(key) || !IsHeaderValue(key)
            || (region is not null && !IsHeaderValue(region))
            || !TryEndpoint(settings["Endpoint"], out var endpoint))
            throw new TranslationException("Налаштуйте HTTPS-адресу, ключ і, за потреби, регіон Azure Translator.");

        var query = new List<KeyValuePair<string, string>>
        {
            new("api-version", "3.0"),
            new("to", request.Target),
            new("textType", "plain"),
            new("profanityAction", request.Profanity switch
            {
                ProfanityMode.None => "NoAction",
                ProfanityMode.Mask => "Marked",
                ProfanityMode.Delete => "Deleted",
                _ => throw new TranslationException("Виберіть коректний режим фільтрації.")
            })
        };
        if (source is not null) query.Add(new("from", source));
        if (request.Profanity == ProfanityMode.Mask) query.Add(new("profanityMarker", "Asterisk"));
        endpoint.Query = string.Join("&", query.Select(item =>
            $"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(item.Value)}"));

        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint.Uri);
        message.Headers.Add("Ocp-Apim-Subscription-Key", key);
        if (!string.IsNullOrWhiteSpace(region)) message.Headers.Add("Ocp-Apim-Subscription-Region", region);
        message.Content = JsonContent.Create(new[] { new { Text = request.Text } }, options: new JsonSerializerOptions());
        try
        {
            using var response = await client.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode) throw new TranslationException(ErrorFor(response.StatusCode));
            using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(body, new JsonDocumentOptions { MaxDepth = 12 }, cancellationToken);
            var items = document.RootElement;
            if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() != 1)
                throw new TranslationException(FormatError);
            var envelope = items[0];
            if (envelope.ValueKind != JsonValueKind.Object
                || !envelope.TryGetProperty("translations", out var translations)
                || translations.ValueKind != JsonValueKind.Array || translations.GetArrayLength() != 1
                || translations[0].ValueKind != JsonValueKind.Object
                || !translations[0].TryGetProperty("text", out var translation)
                || translation.ValueKind != JsonValueKind.String)
                throw new TranslationException(FormatError);

            string? detected = null;
            double? score = null;
            if (envelope.TryGetProperty("detectedLanguage", out var detection) && detection.ValueKind == JsonValueKind.Object
                && detection.TryGetProperty("language", out var language) && language.ValueKind == JsonValueKind.String
                && IsLanguageCode(language.GetString()))
            {
                detected = language.GetString();
                if (detection.TryGetProperty("score", out var confidence) && confidence.ValueKind == JsonValueKind.Number
                    && confidence.TryGetDouble(out var value) && value is >= 0 and <= 1)
                    score = value;
            }
            return new TranslationResult(translation.GetString()!, detected, score);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TranslationException("Azure Translator не відповів вчасно. Повторіть спробу.");
        }
        catch (HttpRequestException) { throw new TranslationException(NetworkError); }
        catch (IOException) { throw new TranslationException(NetworkError); }
        catch (JsonException) { throw new TranslationException(FormatError); }
    }

    private static bool TryEndpoint(string? value, out UriBuilder endpoint)
    {
        endpoint = null!;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 || uri.IsLoopback
            || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return false;

        endpoint = new UriBuilder(uri);
        var route = endpoint.Path.TrimEnd('/');
        if (!route.EndsWith("/translate", StringComparison.OrdinalIgnoreCase))
        {
            if (route.Length == 0 && uri.IdnHost.EndsWith(".cognitiveservices.azure.com", StringComparison.OrdinalIgnoreCase))
                route = "/translator/text/v3.0";
            endpoint.Path = route + "/translate";
        }
        return true;
    }

    private static bool IsLanguageCode(string? language) =>
        language is { Length: >= 2 and <= 20 }
        && char.IsAsciiLetter(language[0]) && char.IsAsciiLetterOrDigit(language[^1])
        && language.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static bool IsHeaderValue(string value) => value.All(c => c is >= '!' and <= '~');

    private static string ErrorFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.BadRequest => "Azure Translator не прийняв запит. Перевірте текст і вибрані мови.",
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AuthError,
        HttpStatusCode.NotFound => "Не знайдено endpoint Azure Translator. Перевірте адресу ресурсу.",
        HttpStatusCode.TooManyRequests => "Досягнуто ліміту запитів Azure Translator. Спробуйте пізніше.",
        HttpStatusCode.RequestEntityTooLarge => "Текст завеликий для Azure Translator.",
        _ => "Azure Translator тимчасово недоступний. Спробуйте пізніше."
    };
}

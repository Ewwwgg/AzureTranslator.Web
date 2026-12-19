using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AzureTranslator.Web.Translation;

public sealed partial class LocalTranslator(HttpClient http, IConfiguration config) : ITranslator
{
    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(config["Translator:LocalEndpoint"], UriKind.Absolute, out var endpoint)
            || !endpoint.IsLoopback || endpoint.Scheme is not ("http" or "https") || endpoint.UserInfo.Length != 0)
            throw new TranslationException("Локальний endpoint має бути на loopback-адресі.");
        var json = JsonSerializer.Serialize(new { text = request.Text, source = request.Source, target = request.Target });
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(endpoint, body, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            throw new TranslationException("Локальна модель не підтримує ці мови або не розпізнала мову. Оберіть вихідну мову вручну.");
        if (!response.IsSuccessStatusCode)
            throw new TranslationException("Локальна модель недоступна. Перевірте запуск Python-сервера та наявність моделей.");
        var result = await response.Content.ReadFromJsonAsync<TranslationResult>(cancellationToken);
        if (result is null || string.IsNullOrWhiteSpace(result.Text))
            throw new TranslationException("Локальна модель повернула порожню відповідь.");
        return result with { Text = ApplyProfanity(result.Text, request.Profanity) };
    }

    public static string ApplyProfanity(string text, ProfanityMode mode) => mode switch
    {
        ProfanityMode.Mask => ProfanityWords().Replace(text, match => new string('*', match.Length)),
        ProfanityMode.Delete => CleanWhitespace(ProfanityWords().Replace(text, "")),
        _ => text
    };

    private static string CleanWhitespace(string text)
        => BeforePunctuation().Replace(RepeatedSpaces().Replace(text, " "), "$1").Trim();

    // Demonstration list only. Azure's filter uses Azure's vocabulary.
    [GeneratedRegex(@"(?<![\p{L}\p{M}\p{Nd}_])(?:fuck(?:ing|ed|er|ers|s)?|shit(?:ty|s)?|damn(?:ed)?|bitch(?:es)?|asshole(?:s)?|лайно|бля(?:ха|дь)?|нахуй|пиздець|хуй|сука|сучий|довбень)(?![\p{L}\p{M}\p{Nd}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex ProfanityWords();
    [GeneratedRegex(@"[ \t]{2,}", RegexOptions.None, 200)]
    private static partial Regex RepeatedSpaces();
    [GeneratedRegex(@"[ \t]+([,.;!?])", RegexOptions.None, 200)]
    private static partial Regex BeforePunctuation();
}

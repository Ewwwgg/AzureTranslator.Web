using AzureTranslator.Web.Models;
using AzureTranslator.Web.Translation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AzureTranslator.Web.Controllers;

[AutoValidateAntiforgeryToken]
public sealed class TranslatorController(TranslatorSettings settings, ITranslator translator) : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => Page(new TranslatorPage());

    [HttpPost("/"), EnableRateLimiting("translate"), RequestSizeLimit(140_000), RequestFormLimits(ValueLengthLimit = 65_536)]
    public async Task<IActionResult> Index([Bind("Text,Source,Target,Profanity")] TranslatorPage page, CancellationToken ct)
    {
        var text = page.Text?.Trim();
        var source = string.IsNullOrWhiteSpace(page.Source) ? null : page.Source;
        if (string.IsNullOrWhiteSpace(text))
            ModelState.AddModelError(nameof(page.Text), "Введіть текст для перекладу.");
        else if (text.Length > settings.Limit)
            ModelState.AddModelError(nameof(page.Text), $"Дозволено не більше {settings.Limit} символів.");
        if (source is not null && !settings.Languages.ContainsKey(source))
            ModelState.AddModelError(nameof(page.Source), "Оберіть доступну вихідну мову.");
        if (string.IsNullOrEmpty(page.Target) || !settings.Languages.ContainsKey(page.Target))
            ModelState.AddModelError(nameof(page.Target), "Оберіть мову перекладу.");
        if (!Enum.IsDefined(page.Profanity))
            ModelState.AddModelError(nameof(page.Profanity), "Оберіть доступний режим фільтрації.");
        if (source is not null && source == page.Target)
            ModelState.AddModelError(nameof(page.Target), "Вихідна мова та мова перекладу мають відрізнятися.");
        if (ModelState.IsValid)
        {
            try
            {
                page.Result = await translator.TranslateAsync(new(text!, source, page.Target, page.Profanity), ct);
            }
            catch (TranslationException ex)
            {
                ModelState.AddModelError("", ex.Message);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested
                && ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                ModelState.AddModelError("", "Сервіс перекладу тимчасово недоступний. Перевірте налаштування та повторіть спробу.");
            }
        }
        return Page(page);
    }

    [HttpGet("/error")]
    public IActionResult Error() => Problem("Сталася помилка. Спробуйте ще раз.");

    private ViewResult Page(TranslatorPage page)
    {
        if (!ModelState.IsValid) Response.StatusCode = 400;
        ViewData["Settings"] = settings;
        return View("Index", page);
    }
}

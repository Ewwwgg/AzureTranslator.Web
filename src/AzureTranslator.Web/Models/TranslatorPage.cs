using AzureTranslator.Web.Translation;

namespace AzureTranslator.Web.Models;

public sealed class TranslatorPage
{
    public string? Text { get; set; }
    public string? Source { get; set; }
    public string Target { get; set; } = "en";
    public ProfanityMode Profanity { get; set; }
    public TranslationResult? Result { get; set; }
}

namespace AzureTranslator.Web.Translation;

public interface ITranslator
{
    Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken);
}

public sealed record TranslationRequest(string Text, string? Source, string Target, ProfanityMode Profanity);

public enum ProfanityMode { None, Mask, Delete }

public sealed record TranslationResult(string Text, string? DetectedLanguage, double? Score);

public sealed class TranslationException(string message) : Exception(message);

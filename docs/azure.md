# Підключення Azure AI Translator

Режим Azure потребує наявного ресурсу Translator та активної підписки. У перевіреному каталозі Azure підписки не було; живі запити не виконувалися, а ресурси не створювалися. HTTP-інтеграцію перевірено автоматично за допомогою тестового `HttpMessageHandler`, не хмарного сервісу.

Установіть `Translator__Mode=Azure`. Налаштуйте `Translator__Endpoint` (наприклад, `https://api.cognitive.microsofttranslator.com/`), `Translator__Region` (регіон ресурсу, якщо він потрібний для обраної схеми автентифікації) і `Translator__Key`. Ключ передається тільки в заголовку `Ocp-Apim-Subscription-Key`. Для розробки можна зберігати його через [.NET Secret Manager](https://learn.microsoft.com/aspnet/core/security/app-secrets), для розгортання використовуйте захищені налаштування середовища або Azure Key Vault. Не додавайте ключ до URL, файлів у Git чи журналів.

Клієнт надсилає `POST /translate?api-version=3.0&to=...` з JSON-масивом об'єктів `{"Text":"..."}`. В авторежимі `from` немає: сервіс визначає мову та може повернути `detectedLanguage.language` і `detectedLanguage.score`. Для регіонального або багатосервісного ресурсу клієнт додає `Ocp-Apim-Subscription-Region`, коли задано регіон. Для користувацького домену Cognitive Services клієнт підтримує шлях `/translator/text/v3.0/translate`.

| Режим | Параметри Azure |
| --- | --- |
| Звичайний | `profanityAction=NoAction` |
| Маскувати | `profanityAction=Marked&profanityMarker=Asterisk` |
| Видаляти | `profanityAction=Deleted` |

Фільтрація залежить від мови й контексту; звичайний режим також не гарантує дослівного збереження кожного слова. Для ручної перевірки після підключення ресурсу надішліть один і той самий нейтральний і тестовий текст у кожному режимі та порівняйте результати. Не підмінюйте хмарні результати скриншотами локального режиму.

Перевірки HTTP-клієнта:

```bash
dotnet run --project tests/AzureTranslator.Tests -c Release
```

Офіційні джерела Microsoft: [Translate v3](https://learn.microsoft.com/azure/ai-services/translator/text-translation/reference/v3/translate), [фільтрація ненормативної лексики](https://learn.microsoft.com/azure/ai-services/translator/profanity-filtering).

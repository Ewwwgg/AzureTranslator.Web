# AzureTranslator.Web

Навчальний проєкт IT STEP: перекладач на **ASP.NET Core MVC (.NET 10)** з україномовним адаптивним інтерфейсом. Можна обрати вихідну й цільову мови, увімкнути автоматичне визначення мови, скопіювати переклад і керувати фільтром ненормативної лексики.

## Що перевірено

- **Локально:** реальний переклад українська ↔ англійська відкритими моделями OPUS-MT з пакетів Argos Translate. Є автоматичне визначення мови, а після перекладу застосовується навчальний словник: без фільтра, маскування зірочками або видалення. Він не імітує словник Azure й не охоплює всі можливі випадки.
- **Azure:** реалізовано HTTP-інтеграцію з Azure AI Translator Text API v3.0. Автоматичні тести перевіряють JSON, заголовки, відсутність `from` у режимі автовизначення, читання `detectedLanguage`, усі три режими `profanityAction` та обробку помилок. Це тести з тестовим HTTP-обробником, а не відповіді живого Azure.
- **Живий Azure не перевірено:** у поточному каталозі Azure Portal не було доступної підписки. Ресурси не створювалися. Усі скриншоти нижче з локального режиму, позначеного в інтерфейсі.

## Локальний запуск

Потрібні Python 3.12 і [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Виконуйте команди з кореня проєкту. Під час першого запуску потрібно завантажити дві відкриті моделі (приблизно 196 МБ разом). Вони не додаються в Git; під час перекладу запити йдуть лише на власний комп’ютер.

1. Створіть середовище: `python -m venv .venv`.
2. Активуйте його: `source .venv/bin/activate` (Bash) або `.\.venv\Scripts\Activate.ps1` (PowerShell).
3. У першому терміналі виконайте:

```bash
python -m pip install -r local/requirements.txt
python local/translator.py --setup
python local/translator.py --serve
```

4. У другому терміналі:

```bash
dotnet run --project src/AzureTranslator.Web --urls http://127.0.0.1:5080
```

5. Відкрийте <http://127.0.0.1:5080>. Наприклад, перекладіть «Ми вивчаємо програмування та створюємо вебзастосунки.» англійською. Для автовизначення виберіть «Визначити автоматично» й введіть англійський текст із кількох слів. У локальному інтерфейсі ліміт — 500 символів. [Деталі моделей і джерела](docs/local.md).

## Режим Azure

Використовуйте наявний Azure AI Translator. Установіть:

| Змінна середовища | Призначення |
| --- | --- |
| `Translator__Mode` | `Azure` (типово `Local`) |
| `Translator__Endpoint` | HTTPS-адреса Translator, наприклад `https://api.cognitive.microsofttranslator.com` |
| `Translator__Region` | Регіон ресурсу, якщо цього потребує його схема автентифікації |
| `Translator__Key` | Ключ ресурсу: лише змінна середовища, Secret Manager або Key Vault |

Для локального сервера можна змінити `Translator__LocalEndpoint`; допускається лише loopback. [Безпечний шаблон без ключа](src/AzureTranslator.Web/appsettings.json) · [Інструкція Azure](docs/azure.md). Не публікуйте ключі, не виводьте їх у журнал і не передавайте їх у браузер. Типова конфігурація MVC дозволяє лише localhost; для зовнішнього розгортання використовуйте HTTPS, правильний `AllowedHosts`, контроль доступу та квоти ресурсу.

## Тести

```bash
dotnet build src/AzureTranslator.Web -c Release
dotnet run --project tests/AzureTranslator.Tests -c Release
dotnet run --project tests/AzureTranslator.FilterTests -c Release
```

Для браузерного тесту запустіть обидва локальні процеси, а потім виконайте:

```bash
python -m pip install playwright==1.62.0 Pillow==13.0.0
python -m playwright install chromium
python tests/check_browser.py
```

## Скриншоти реального локального запуску

- [Ручний вибір мов](Screenshots/01-translation.webp) · [автовизначення](Screenshots/02-auto-detect.webp).
- Той самий текст: [без фільтра](Screenshots/03-profanity-none.webp) · [маскування](Screenshots/04-profanity-mask.webp) · [видалення](Screenshots/05-profanity-delete.webp).
- [Мобільний вигляд](Screenshots/06-mobile.webp).
